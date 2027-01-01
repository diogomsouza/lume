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

    internal static FanMap? ForBoard(BoardInfo board) => (board.Vendor, board.Product) switch
    {
        (BoardVendor.Asus, _) => ForProduct(board.Product),
        (BoardVendor.Gigabyte, "B650 AORUS ELITE" or "B650 AORUS ELITE AX" or "B650 GAMING X AX" or
            "B650M AORUS ELITE" or "B650M AORUS ELITE AX" or "B650M AORUS PRO AX" or "B650 EAGLE AX" or
            "B650 AORUS ELITE V2" or "B650 AORUS ELITE AX V2" or "B650 AORUS ELITE AX ICE") =>
            new("ITE IT8689E", ["CPU Fan", "System Fan #1", "System Fan #2"], null, 2, FanBanks.Ite8689, 0, 1),
        (BoardVendor.Msi, "B360M PRO-VDH (MS-7B24)" or "B450-A PRO (MS-7B86)" or "MPG X570 GAMING PLUS (MS-7C37)") =>
            new("Nuvoton NCT6797D", ["CPU Fan", "System Fan #1", "System Fan #2"], null, 3, FanBanks.Nuvoton, 1, 2),
        (BoardVendor.Msi, "MPG Z390 GAMING EDGE AC (MS-7B17)") =>
            new("Nuvoton NCT6797D", ["CPU Fan", "System Fan #1", "System Fan #2"], null, 2, FanBanks.Nuvoton, 1, 5),
        (BoardVendor.AsRock, "B850M STEEL LEGEND WIFI") =>
            new("Nuvoton NCT6799D", ["CPU Fan #1", "Chassis Fan #1", "Chassis Fan #2"], null, 4, FanBanks.Nuvoton, 1, 3),
        (BoardVendor.AsRock, "X870E TAICHI" or "X870E TAICHI LITE") =>
            new("Nuvoton NCT6799D", ["CPU Fan #1", "Chassis Fan #1", "Chassis Fan #2"], null, 4, FanBanks.Nuvoton),
        (BoardVendor.AsRock, "X870E NOVA WIFI") =>
            new("Nuvoton NCT6796D-S", ["CPU Fan #1", "Chassis Fan #1", "Chassis Fan #2"], null, 5, FanBanks.Nuvoton),
        _ => null
    };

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
        if (this.Banks != FanBanks.Asus)
        {
            // These boards can omit unused sensors or expose other controls,
            // including pumps. Require a unique pair at each specific hardware index.
            for (int i = 0; i < this.Outputs.Length; i++)
            {
                int index = this.Outputs[i];
                string label = this.Labels[i];

                if (chip != this.Chip ||
                    fans.Where(s => s.Index == index || s.Name == label).ToArray() is not [var fan] ||
                    controls.Where(s => s.Index == index || s.Name == label).ToArray() is not [var control] ||
                    fan.Index != index ||
                    control.Index != index ||
                    fan.Name != label ||
                    control.Name != label ||
                    !Available(control))
                {
                    return false;
                }
            }

            return true;
        }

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

        return [Find("CPU Fan", "CPU Fan #1", "CPU #1", "CPU_FAN", "CPU_FAN1"), Find("CPU Optional Fan", "CPU_OPT"),
            Find("Chassis Fan #1", "Chassis Fan 1", "Chassis #1", "CHA_FAN1", "System Fan #1", "SYS_FAN1"),
            Find("Chassis Fan #2", "Chassis Fan 2", "Chassis #2", "CHA_FAN2", "System Fan #2", "SYS_FAN2")];
    }
}
