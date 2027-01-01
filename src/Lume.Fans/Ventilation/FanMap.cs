using LibreHardwareMonitor.Hardware;
using Lume.Shared;

namespace Lume.Fans.Ventilation;

internal enum FanBanks { Asus, Nuvoton, Ite8689 }

// Physical indices and names correspond to LibreHardwareMonitor 0.9.6.
// CPU_OPT shares the CPU signal only on the supported ASUS layouts.
internal sealed record FanMap(string Chip, string[] Labels, int? CpuOptional, int Case2 = 2,
    FanBanks Banks = FanBanks.Asus, int Cpu = 1, int Case1 = 0)
{
    internal int[] Outputs { get; } = [Cpu, Case1, Case2];

    internal int Channels => (this.Cpu >= 0 ? 1 : 0) | (this.Case1 >= 0 ? 2 : 0) | (this.Case2 >= 0 ? 4 : 0);

    internal string Signature => $"{this.Chip}/{this.Cpu}/{this.Case1}/{this.Case2}";

    // Only these controllers have a known manual mode, readback and restore path.
    // The register family never identifies which connector is wired to a pin.
    internal static FanBanks? Controller(BoardVendor vendor, string chip) => (vendor, chip) switch
    {
        (BoardVendor.Gigabyte, "ITE IT8689E") => FanBanks.Ite8689,
        (BoardVendor.Msi, "Nuvoton NCT6797D") => FanBanks.Nuvoton,
        (BoardVendor.AsRock, "Nuvoton NCT6799D" or "Nuvoton NCT6796D-S" or "Nuvoton NCT6796D" or "Nuvoton NCT6796D-R") => FanBanks.Nuvoton,
        (BoardVendor.Asus, "Nuvoton NCT6798D" or "Nuvoton NCT6799D" or "Nuvoton NCT6701D") => FanBanks.Asus,
        _ => null
    };

    // Only these layouts could have a recovery record without a pin signature.
    // A previous pin assignment can veto a conflict, never authorize a new output.
    internal static int[]? PreviousOutputs(BoardInfo board) => (board.Vendor, board.Product) switch
    {
        (BoardVendor.Asus, _) => ForProduct(board.Product)?.Outputs,
        (BoardVendor.Gigabyte, "B650 AORUS ELITE" or "B650 AORUS ELITE AX" or "B650 GAMING X AX" or
            "B650M AORUS ELITE" or "B650M AORUS ELITE AX" or "B650M AORUS PRO AX" or "B650 EAGLE AX" or
            "B650 AORUS ELITE V2" or "B650 AORUS ELITE AX V2" or "B650 AORUS ELITE AX ICE") => [0, 1, 2],
        (BoardVendor.Msi, "B360M PRO-VDH (MS-7B24)" or "B450-A PRO (MS-7B86)" or "MPG X570 GAMING PLUS (MS-7C37)") => [1, 2, 3],
        (BoardVendor.Msi, "MPG Z390 GAMING EDGE AC (MS-7B17)") => [1, 5, 2],
        (BoardVendor.AsRock, "B850M STEEL LEGEND WIFI") => [1, 3, 4],
        (BoardVendor.AsRock, "X870E TAICHI" or "X870E TAICHI LITE") => [1, 0, 4],
        (BoardVendor.AsRock, "X870E NOVA WIFI") => [1, 0, 5],
        _ => null
    };

    // LHM supplies the physical indices. Never infer a role from fan order,
    // a PWM percentage, a generic label, or a connector also labelled as a pump.
    internal static FanMap? Discover(BoardInfo board, string chip, ISensor[] fans, ISensor[] controls)
    {
        var vendor = board.Vendor;

        // These ASRock revisions use different Nuvoton variants with a common
        // LHM label format. A contradiction must not authorize a different pin.
        bool contradictsLayout = vendor == BoardVendor.AsRock && board.Product switch
        {
            "X870E NOVA WIFI" => chip != "Nuvoton NCT6796D-S",
            "B850M STEEL LEGEND WIFI" or "X870E TAICHI" or "X870E TAICHI LITE" => chip != "Nuvoton NCT6799D",
            _ => false
        };

        if (contradictsLayout || Controller(vendor, chip) is not FanBanks banks)
        {
            return null;
        }

        var readings = Monitor(fans);
        var outputs = Monitor(controls);
        int last = banks == FanBanks.Ite8689 ? 2 : 6;

        int Pin(int position, int? expected)
        {
            var fan = readings[position];
            var pwm = outputs[position];

            if (fan == null ||
                pwm == null ||
                fan.Index < 0 ||
                fan.Index > last ||
                fan.Index != pwm.Index ||
                (expected.HasValue && fan.Index != expected.Value) ||
                !fan.Name.Equals(pwm.Name, StringComparison.OrdinalIgnoreCase) ||
                fans.Count(s => s.Index == fan.Index) != 1 ||
                controls.Count(s => s.Index == fan.Index) != 1 ||
                !Available(pwm))
            {
                return -1;
            }

            return fan.Index;
        }

        var previous = PreviousOutputs(board);
        int cpu = Pin(0, previous?[0]);
        int case1 = Pin(2, previous?[1]);
        int case2 = Pin(3, previous?[2]);

        if (banks == FanBanks.Asus && (readings[1] is not { Index: >= 0 and <= 6 } optional ||
            fans.Count(s => s.Index == optional.Index) != 1 ||
            controls
                .Any(s =>
                    s.Index == optional.Index ||
                    s.Name.Equals("CPU Optional Fan", StringComparison.OrdinalIgnoreCase) ||
                    s.Name.Equals("CPU_OPT", StringComparison.OrdinalIgnoreCase))))
        {
            // A missing second tachometer or a separate CPU_OPT control does not confirm a shared CPU signal.
            cpu = -1;
        }

        // Several ASRock maps shorten CHA_FAN/WP to "Chassis Fan". Without
        // a separately identified pump output, those pins remain read-only.
        if (vendor == BoardVendor.AsRock && !controls.Any(s => s.Name is "AIO Pump" or "CPU Fan #2 / Pump" or "Water Pump"))
        {
            case1 = -1;
            case2 = -1;
        }

        if (cpu < 0 && case1 < 0 && case2 < 0)
        {
            return null;
        }

        return new FanMap(chip, [], readings[1]?.Index, case2, banks, cpu, case1);
    }

    // Preserve the stricter, measured ASUS layouts, including the CPU_OPT
    // tachometer on the embedded controller and the generic TUF labels.
    internal static FanMap? ForProduct(string product) => product switch
    {
        // This is the only board whose generic LHM indices were measured directly.
        "TUF GAMING B860M-PLUS WIFI" => new("Nuvoton NCT6701D", ["Fan #1", "Fan #2", "Fan #3", "Fan #4", "Fan #5", "Fan #6", "Fan #7"], 5),
        "TUF GAMING B760M-PLUS WIFI D4" => new("Nuvoton NCT6798D", ["Chassis Fan 1", "CPU Fan", "CPU Optional Fan", "Chassis Fan 2", "Chassis Fan 3", "AIO Pump"], 2, 3),
        "PROART B760-CREATOR D4" => new("Nuvoton NCT6798D", ["Chassis Fan #1", "CPU Fan", "Chassis Fan #2", "Chassis Fan #3", "Chassis Fan #4", "CPU Optional Fan", "AIO Pump"], 5),
        "ROG MAXIMUS XI FORMULA" => new("Nuvoton NCT6798D", ["Chassis Fan 1", "CPU Fan", "Chassis Fan 2", "Chassis Fan 3", "High Amp Fan", "Water Pump+", "AIO Pump"], null),
        "ROG MAXIMUS Z790 DARK HERO" => new("Nuvoton NCT6798D",
            ["Chassis Fan #1", "CPU Fan", "Chassis Fan #2", "Chassis Fan #3", "Chassis Fan #4", "Water Pump", "AIO Pump"],
            null),
        "ROG STRIX Z790-E GAMING WIFI II" => new("Nuvoton NCT6798D",
            ["Chassis Fan #1", "CPU Fan", "Chassis Fan #2", "Chassis Fan #3", "Chassis Fan #4", "Chassis Fan #5", "AIO Pump"],
            null),
        _ => null
    };

    internal bool Matches(string chip, ISensor[] fans, ISensor[] controls)
    {
        if (chip != this.Chip || fans.Length != this.Labels.Length || controls.Length != this.Labels.Length)
        {
            return false;
        }

        for (int i = 0; i < this.Labels.Length; i++)
        {
            if (fans[i].Index != i ||
                controls[i].Index != i ||
                !this.Labels[i].Equals(fans[i].Name, StringComparison.OrdinalIgnoreCase) ||
                !this.Labels[i].Equals(controls[i].Name, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return this.Outputs.All(i => Available(controls[i]));
    }

    private static bool Available(ISensor sensor) =>
        sensor.Control is { SoftwareValue: 100, ControlMode: ControlMode.Undefined, MinSoftwareValue: 0, MaxSoftwareValue: 100 } output &&
        ReferenceEquals(output.Sensor, sensor);

    // Only unambiguous, explicitly named sensors are useful outside a known map.
    // These labels alone never confer permission to write to a control.
    internal static ISensor?[] Monitor(ISensor[] fans)
    {
        ISensor? Find(params string[] names)
        {
            var matches = fans.Where(s => names.Contains(s.Name, StringComparer.OrdinalIgnoreCase)).ToArray();

            return matches.Length == 1 ? matches[0] : null;
        }

        return [Find("CPU Fan", "CPU Fan #1", "CPU Fan 1", "CPU #1", "CPU_FAN", "CPU_FAN1"), Find("CPU Optional Fan", "CPU_OPT"),
            Find("Chassis Fan #1", "Chassis Fan 1", "Chassis #1", "CHA_FAN1", "System Fan #1", "System Fan 1", "SYS_FAN1"),
            Find("Chassis Fan #2", "Chassis Fan 2", "Chassis #2", "CHA_FAN2", "System Fan #2", "System Fan 2", "SYS_FAN2")];
    }
}
