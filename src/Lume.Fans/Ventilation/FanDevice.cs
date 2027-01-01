using System.Globalization;
using System.ServiceProcess;
using LibreHardwareMonitor.Hardware;
using Lume.Shared;
using Microsoft.Win32;

namespace Lume.Fans.Ventilation;

internal sealed class FanDevice : IFanDevice
{
    private const string RecoveryKey = @"SOFTWARE\Lume.Fans.Pending";
    private Computer? computer;
    private BoardInfo? identity;
    private FanMap? map;
    private IHardware? cpu;
    private IHardware chip = null!;
    private IHardware? embedded;
    private ISensor? temperature;
    private ISensor?[] tachometers = [];
    private IControl[] outputs = [];

    public FanState Availability
    {
        get
        {
            var detected = BoardInfo.Read();

            if (detected.Vendor == BoardVendor.Unknown || (this.identity != null && this.identity != detected))
            {
                return FanState.Unsupported;
            }

            bool conflict = detected.Vendor switch
            {
                BoardVendor.Asus => Running("AsusFanControlService"),
                BoardVendor.Gigabyte => Running("GCCService") || Running("GCCMonitorService") || Running("GService"),
                BoardVendor.Msi => Running("MSI_Central_Service") || Running("MSI Center Service"),
                BoardVendor.AsRock => Running("AsrSvc") || Running("AsrAOD"),
                _ => false
            };

            if (conflict)
            {
                return detected.Vendor == BoardVendor.Asus ? FanState.AsusConflict : FanState.ControllerConflict;
            }

            return ServiceStatus("PawnIO") == ServiceControllerStatus.Running ? FanState.Ready : FanState.MissingDriver;
        }
    }

    private static bool Running(string name) => ServiceStatus(name) is { } status && status != ServiceControllerStatus.Stopped;

    private static ServiceControllerStatus? ServiceStatus(string name)
    {
        using var service = new ServiceController(name);

        try
        {
            return service.Status;
        }
        catch (InvalidOperationException error) when (error.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: 1060 })
        {
            return null;
        }
    }

    // The mask survives process termination and clears on reboot.
    public int Pending
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(RecoveryKey);

            int mask = (int)(key?.GetValue("Channels") ?? 0);

            if (mask == 0)
            {
                return 0;
            }

            // Older versions used this mask only on the B860M. A pending bit
            // must never be interpreted using another board's physical outputs.
            var owner = key?.GetValue("Product") as string ?? "TUF GAMING B860M-PLUS WIFI";

            var board = BoardInfo.Read();

            return board.Vendor != BoardVendor.Unknown && owner == board.RecoveryId ? mask : -1;
        }
        set
        {
            using var key = Registry.LocalMachine.CreateSubKey(RecoveryKey, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile);

            if (value != 0)
            {
                key.SetValue("Product", this.identity?.RecoveryId ?? throw new InvalidOperationException());
            }

            key.SetValue("Channels", value, RegistryValueKind.DWord);
        }
    }

    private void Open()
    {
        this.identity = BoardInfo.Read();
        var candidate = FanMap.ForBoard(this.identity);
        this.computer = new Computer(new Settings()) { IsMotherboardEnabled = true, IsCpuEnabled = true };
        this.computer.Open();

        if (this.identity.Vendor == BoardVendor.Unknown ||
            this.computer.Hardware.Where(h => h.HardwareType == HardwareType.Motherboard).ToArray() is not [var board] ||
            !board.Name.Trim().Equals(this.identity.Manufacturer + " " + this.identity.Model, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var chips = board.SubHardware.Where(h => h.HardwareType == HardwareType.SuperIO).ToArray();

        if (chips.Length > 1 && this.identity.Vendor != BoardVendor.Asus && candidate != null)
        {
            chips = chips.Where(h => h.Name == candidate.Chip).ToArray();
        }

        if (chips.Length != 1)
        {
            return;
        }

        this.chip = chips[0];
        this.chip.Update();

        var sensors = this.chip.Sensors;
        var fans = sensors.Where(s => s.SensorType == SensorType.Fan).OrderBy(s => s.Index).ToArray();
        var controls = sensors.Where(s => s.SensorType == SensorType.Control).OrderBy(s => s.Index).ToArray();

        this.tachometers = FanMap.Monitor(fans);

        if (candidate == null ||
            !candidate.Matches(this.chip.Name, fans, controls) ||
            this.computer.Hardware.Where(h => h.HardwareType == HardwareType.Cpu).ToArray() is not [var processor])
        {
            return;
        }

        ISensor? optional;

        if (candidate.Banks != FanBanks.Asus)
        {
            optional = this.tachometers[1];
        }
        else if (candidate.CpuOptional is int index)
        {
            optional = fans[index];
        }
        else if (board.SubHardware.Where(h => h.HardwareType == HardwareType.EmbeddedController).ToArray() is [var ec] &&
            ec.Sensors.Where(s => s.SensorType == SensorType.Fan && s.Name == "CPU Optional Fan").ToArray() is [var sensor])
        {
            this.embedded = ec;
            optional = sensor;
        }
        else
        {
            return;
        }

        ISensor Tachometer(int channel) => fans.Single(sensor => sensor.Index == candidate.Outputs[channel]);
        this.tachometers = [Tachometer(0), optional, Tachometer(1), Tachometer(2)];
        processor.Update();

        if (processor.Sensors.Where(s => s.SensorType == SensorType.Temperature && s.Name is "CPU Package" or "Core (Tctl/Tdie)" or "Core (Tctl)").ToArray() is not [var package])
        {
            return;
        }

        this.cpu = processor;
        this.temperature = package;
        this.outputs = candidate.Outputs.Select(i => controls.Single(s => s.Index == i).Control).ToArray();
        this.map = candidate;
    }

    private int[] ReadSpeeds()
    {
        // An unsuccessful LHM update can leave the last value in place. Reset
        // the minimum on these private sensors to distinguish a fresh sample.
        foreach (var sensor in this.tachometers)
        {
            sensor?.ResetMin();
        }

        this.chip.Update();

        this.embedded?.Update();

        return this.tachometers.Select(s => s?.Min is float rpm and >= 0 and <= 65534 ? (int)Math.Round(rpm) : -1).ToArray();
    }

    public FanReading Read(bool controlsOnly = false)
    {
        if (this.computer == null)
        {
            this.Open();
        }

        if (!this.tachometers.Any(s => s != null) || (controlsOnly && this.map == null))
        {
            return new FanReading([], [], [], [], -1, FanState.Unsupported);
        }

        // A busy bus may return an incomplete report or only FF bytes.
        // Read once more to avoid mistaking a bad sample for a stopped fan.
        for (int attempt = 0; ; attempt++)
        {
            int[] rpm = controlsOnly ? [] : this.ReadSpeeds();

            if (this.map == null)
            {
                return new FanReading([], [], [], rpm, -1, FanState.Monitoring);
            }

            int degrees = -1;

            if (!controlsOnly)
            {
                this.temperature!.ResetMin();
                this.cpu!.Update();

                if (this.temperature.Min is float value and >= 5 and <= 110)
                {
                    degrees = (int)Math.Ceiling(value);
                }
            }

            try
            {
                var reading = Decode(this.map, this.chip.GetReport(), rpm, degrees);

                if (attempt != 0 || !reading.Sources.All(s => s == 0xFF))
                {
                    return reading;
                }
            }
            catch (InvalidDataException) when (attempt == 0)
            {
                // Access is temporarily unavailable.
            }

            Thread.Sleep(100);
        }
    }

    // NCT6701D and NCT6798D use the same bank offsets in LHM 0.9.6.
    // Fail if the format changes. All writes go through the public IControl API.
    internal static FanReading Decode(FanMap map, string report, int[] rpm, int degrees)
    {
        if (map.Banks == FanBanks.Ite8689)
        {
            return DecodeIte(report, rpm, degrees);
        }

        int[] sources = new int[3], modes = new int[3], commands = new int[3];
        int found = 0;

        Span<byte> bytes = stackalloc byte[16];

        foreach (var line in report.Split('\n'))
        {
            var row = line.AsSpan().Trim();

            if (row.Length < 5)
            {
                continue;
            }

            int output = row[..4] switch { "0100" => 0, "0200" => 1, "0300" => 2, "0800" => 3, "0900" => 4, "0A00" => 5, _ => -1 };
            int index = Array.IndexOf(map.Outputs, output);

            if (index < 0 || !char.IsWhiteSpace(row[4]))
            {
                continue;
            }

            var fields = row.ToString().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);

            if (fields.Length != 17 || (found & (1 << index)) != 0)
            {
                throw new InvalidDataException("Invalid control bank.");
            }

            for (int i = 0; i < bytes.Length; i++)
            {
                if (fields[i + 1].Length != 2 ||
                    !byte.TryParse(fields[i + 1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
                {
                    throw new InvalidDataException("Invalid control register.");
                }
            }

            sources[index] = bytes[0];
            modes[index] = bytes[2];
            commands[index] = bytes[9];
            found |= 1 << index;
        }

        if (found != 7)
        {
            throw new InvalidDataException("Incomplete controller report.");
        }

        return new FanReading(sources, modes, commands, rpm, degrees, Banks: map.Banks);
    }

    // The IT8689E dump contains four banks. Only bank zero has the three
    // primary fan mode registers and their separate eight-bit PWM commands.
    private static FanReading DecodeIte(string report, int[] rpm, int degrees)
    {
        var rows = new Dictionary<int, string[]>();
        bool selected = false;
        bool found = false;

        foreach (string line in report.Split('\n'))
        {
            string row = line.Trim();

            if (row.StartsWith("Environment Controller Registers Bank ", StringComparison.Ordinal))
            {
                selected = row == "Environment Controller Registers Bank 0";

                if (selected && found)
                {
                    throw new InvalidDataException("Duplicate ITE control bank.");
                }

                found |= selected;
                continue;
            }

            if (!selected || row.Length < 3 || !char.IsWhiteSpace(row[2]) || row[..2] is not ("10" or "60" or "70"))
            {
                continue;
            }

            var fields = row.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);

            if (fields.Length != 17 || !rows.TryAdd(Convert.ToInt32(fields[0], 16), fields))
            {
                throw new InvalidDataException("Invalid ITE control bank.");
            }
        }

        int ReadByte(int register)
        {
            if (!rows.TryGetValue(register & 0xF0, out var fields) ||
                fields[1 + (register & 15)].Length != 2 ||
                !byte.TryParse(fields[1 + (register & 15)], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte value))
            {
                throw new InvalidDataException("Incomplete ITE control bank.");
            }

            return value;
        }

        int main = ReadByte(0x13);

        return new FanReading([main, main, main],
            [ReadByte(0x15), ReadByte(0x16), ReadByte(0x17)],
            [ReadByte(0x63), ReadByte(0x6B), ReadByte(0x73)],
            rpm,
            degrees,
            Banks: FanBanks.Ite8689);
    }

    public void Set(int channel, int? percent)
    {
        if (this.map == null)
        {
            throw new InvalidOperationException("No verified PWM channel map.");
        }

        if (percent == null)
        {
            this.outputs[channel].SetDefault();
        }
        else if (percent is >= 75 and <= 100 && this.Availability == FanState.Ready)
        {
            this.outputs[channel].SetSoftware(percent.Value);
        }
        else
        {
            throw new InvalidOperationException("PWM command blocked.");
        }
    }

    public void Close() => this.computer?.Close();

    // LHM switches modes before updating the value. The first write must be safe.
    private sealed class Settings : ISettings
    {
        public bool Contains(string name) => name.EndsWith("/control/value", StringComparison.Ordinal);

        public string GetValue(string name, string value) => this.Contains(name) ? "100" : value;

        public void SetValue(string name, string value)
        {
        }

        public void Remove(string name)
        {
        }
    }
}
