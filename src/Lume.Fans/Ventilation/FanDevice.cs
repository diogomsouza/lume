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
    private string? product;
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
            if (ServiceStatus("AsusFanControlService") is { } status && status != ServiceControllerStatus.Stopped)
            {
                return FanState.AsusConflict;
            }

            var detected = BoardProduct();

            if (detected == null || (this.product != null && this.product != detected))
            {
                return FanState.Unsupported;
            }

            return ServiceStatus("PawnIO") == ServiceControllerStatus.Running ? FanState.Ready : FanState.MissingDriver;
        }
    }

    private static string? BoardProduct()
    {
        using var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        var manufacturer = (bios?.GetValue("BaseBoardManufacturer") as string)?.Trim();
        var model = (bios?.GetValue("BaseBoardProduct") as string)?.Trim();

        return string.Equals(manufacturer, "ASUSTeK COMPUTER INC.", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(model) ? model.ToUpperInvariant() : null;
    }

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

            return owner == BoardProduct() ? mask : -1;
        }
        set
        {
            using var key = Registry.LocalMachine.CreateSubKey(RecoveryKey, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile);

            if (value != 0)
            {
                key.SetValue("Product", this.product ?? throw new InvalidOperationException());
            }

            key.SetValue("Channels", value, RegistryValueKind.DWord);
        }
    }

    private void Open()
    {
        this.product = BoardProduct();
        this.computer = new Computer(new Settings()) { IsMotherboardEnabled = true, IsCpuEnabled = true };
        this.computer.Open();

        if (this.product == null ||
            this.computer.Hardware.Where(h => h.HardwareType == HardwareType.Motherboard).ToArray() is not [var board] ||
            !board.Name.Trim().Equals("ASUS " + this.product, StringComparison.OrdinalIgnoreCase) ||
            board.SubHardware.Where(h => h.HardwareType == HardwareType.SuperIO).ToArray() is not [var controller])
        {
            return;
        }

        this.chip = controller;
        this.chip.Update();

        var sensors = this.chip.Sensors;
        var fans = sensors.Where(s => s.SensorType == SensorType.Fan).OrderBy(s => s.Index).ToArray();
        var controls = sensors.Where(s => s.SensorType == SensorType.Control).OrderBy(s => s.Index).ToArray();
        var candidate = FanMap.ForProduct(this.product);

        this.tachometers = FanMap.Monitor(fans);

        if (candidate == null ||
            !candidate.Matches(this.chip.Name, fans, controls) ||
            this.computer.Hardware.Where(h => h.HardwareType == HardwareType.Cpu).ToArray() is not [var processor])
        {
            return;
        }

        ISensor optional;

        if (candidate.CpuOptional is int index)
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

        this.tachometers = [fans[candidate.Outputs[0]], optional, fans[candidate.Outputs[1]], fans[candidate.Outputs[2]]];
        processor.Update();

        if (processor.Sensors.Where(s => s.SensorType == SensorType.Temperature && s.Name == "CPU Package").ToArray() is not [var package])
        {
            return;
        }

        this.cpu = processor;
        this.temperature = package;
        this.outputs = candidate.Outputs.Select(i => controls[i].Control).ToArray();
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
                this.cpu!.Update();

                if (this.temperature!.Value is float value and >= 5 and <= 110)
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

            int output = row[..4] switch { "0100" => 0, "0200" => 1, "0300" => 2, "0800" => 3, _ => -1 };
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

        return new FanReading(sources, modes, commands, rpm, degrees);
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
