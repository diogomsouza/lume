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
    private bool generic;
    private IControl?[] outputs = [];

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

            if (board.Vendor == BoardVendor.Unknown || owner != board.RecoveryId)
            {
                return -1;
            }

            // Recovery reads Pending again after discovery. Never replay a logical
            // channel against a different chip, connector order or partial map.
            if (this.map != null)
            {
                if (key?.GetValue("Mapping") is { } signature)
                {
                    return signature is string mapping && mapping == this.map.Signature ? mask : -1;
                }

                // Older versions could only acquire their original complete map.
                if (FanMap.PreviousOutputs(board) is not { } previous || !this.map.Outputs.SequenceEqual(previous))
                {
                    return -1;
                }
            }

            return mask;
        }
        set
        {
            using var key = Registry.LocalMachine.CreateSubKey(RecoveryKey, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile);

            if (value != 0)
            {
                if (this.map == null || (value & this.map.Channels) != value)
                {
                    throw new InvalidOperationException("Cannot acquire unmapped fan outputs.");
                }

                key.SetValue("Mapping", this.map.Signature);
                key.SetValue("Product", this.identity?.RecoveryId ?? throw new InvalidOperationException());
            }

            key.SetValue("Channels", value, RegistryValueKind.DWord);
        }
    }

    private void Open()
    {
        this.identity = BoardInfo.Read();
        var legacy = this.identity.Vendor == BoardVendor.Asus ? FanMap.ForProduct(this.identity.Product) : null;
        this.computer = new Computer(new Settings()) { IsMotherboardEnabled = true, IsCpuEnabled = true };
        this.computer.Open();

        if (this.identity.Vendor == BoardVendor.Unknown ||
            this.computer.Hardware.Where(h => h.HardwareType == HardwareType.Motherboard).ToArray() is not [var board] ||
            !board.Name.Trim().Equals(this.identity.Manufacturer + " " + this.identity.Model, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var chips = board.SubHardware.Where(h => h.HardwareType == HardwareType.SuperIO).ToArray();

        if (chips.Length > 1 && this.identity.Vendor != BoardVendor.Asus)
        {
            chips = chips.Where(h => FanMap.Controller(this.identity.Vendor, h.Name) != null).ToArray();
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

        if (legacy == null && this.tachometers.All(s => s == null))
        {
            // Show only numbered tachometers. These have no CPU or case role.
            ISensor? Numbered(int index) => fans.Where(s => s.Index == index).ToArray() is [var fan] &&
                fan.Name == $"Fan #{index + 1}" ? fan : null;

            this.tachometers = [Numbered(0), null, Numbered(1), Numbered(2)];
            this.generic = true;

            return;
        }

        var candidate = legacy ?? FanMap.Discover(this.identity, this.chip.Name, fans, controls);

        if (candidate == null ||
            (legacy != null && !legacy.Matches(this.chip.Name, fans, controls)) ||
            this.computer.Hardware.Where(h => h.HardwareType == HardwareType.Cpu).ToArray() is not [var processor])
        {
            return;
        }

        if (legacy != null)
        {
            ISensor optional;

            if (legacy.CpuOptional is int index)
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

            this.tachometers = [fans[legacy.Cpu], optional, fans[legacy.Case1], fans[legacy.Case2]];
        }

        processor.Update();

        if (processor.Sensors.Where(s => s.SensorType == SensorType.Temperature && s.Name is "CPU Package" or "Core (Tctl/Tdie)" or "Core (Tctl)").ToArray() is not [var package])
        {
            return;
        }

        this.cpu = processor;
        this.temperature = package;
        this.outputs = candidate.Outputs.Select(i => i < 0 ? null : controls.Single(s => s.Index == i).Control).ToArray();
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
                return new FanReading([], [], [], rpm, -1, FanState.Monitoring, Generic: this.generic);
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

    // The supported Nuvoton families use these bank offsets in LHM 0.9.6.
    // Fail if the format changes. All writes go through the public IControl API.
    internal static FanReading Decode(FanMap map, string report, int[] rpm, int degrees)
    {
        if (map.Banks == FanBanks.Ite8689)
        {
            return DecodeIte(map, report, rpm, degrees);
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

            int output = row[..4] switch { "0100" => 0, "0200" => 1, "0300" => 2, "0800" => 3, "0900" => 4, "0A00" => 5, "0B00" => 6, _ => -1 };
            int index = output < 0 ? -1 : Array.IndexOf(map.Outputs, output);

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

        if (found != map.Channels)
        {
            throw new InvalidDataException("Incomplete controller report.");
        }

        return new FanReading(sources, modes, commands, rpm, degrees, Banks: map.Banks, Channels: map.Channels);
    }

    // The IT8689E dump contains four banks. Only bank zero has the three
    // primary fan mode registers and their separate eight-bit PWM commands.
    private static FanReading DecodeIte(FanMap map, string report, int[] rpm, int degrees)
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

        int[] modes = new int[3], commands = new int[3];

        for (int i = 0; i < map.Outputs.Length; i++)
        {
            int pin = map.Outputs[i];

            if (pin >= 0)
            {
                modes[i] = ReadByte(0x15 + pin);
                commands[i] = ReadByte(0x63 + 8 * pin);
            }
        }

        return new FanReading([main, main, main], modes, commands, rpm, degrees, Banks: FanBanks.Ite8689, Channels: map.Channels);
    }

    public void Set(int channel, int? percent)
    {
        if (this.map == null || channel is < 0 or > 2 || this.outputs[channel] is not { } output)
        {
            throw new InvalidOperationException("No verified PWM channel map.");
        }

        if (percent == null)
        {
            output.SetDefault();
        }
        else if (percent is >= 75 and <= 100 && this.Availability == FanState.Ready)
        {
            output.SetSoftware(percent.Value);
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
