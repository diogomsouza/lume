using LibreHardwareMonitor.Hardware;

namespace Lume.Fans.Ventilation;

// The header names and indices are from LibreHardwareMonitor 0.9.6. CPU_OPT
// shares CPU_FAN's PWM signal on these boards, including when its RPM is on the EC.
internal sealed record FanMap(string Chip, string[] Labels, int? CpuOptional, int Case2 = 2)
{
    internal int[] Outputs { get; } = [1, 0, Case2];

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

        return this.Outputs
            .All(i =>
                controls[i].Control is { SoftwareValue: 100, ControlMode: ControlMode.Undefined, MinSoftwareValue: 0, MaxSoftwareValue: 100 } output &&
                ReferenceEquals(output.Sensor, controls[i]));
    }

    // Only unambiguous, explicitly named sensors are useful outside a known map.
    // These labels alone never confer permission to write to a control.
    internal static ISensor?[] Monitor(ISensor[] fans)
    {
        ISensor? Find(params string[] names)
        {
            var matches = fans.Where(s => names.Contains(s.Name, StringComparer.OrdinalIgnoreCase)).ToArray();

            return matches.Length == 1 ? matches[0] : null;
        }

        return [Find("CPU Fan", "CPU_FAN"), Find("CPU Optional Fan", "CPU_OPT"),
            Find("Chassis Fan #1", "Chassis Fan 1", "CHA_FAN1"), Find("Chassis Fan #2", "Chassis Fan 2", "CHA_FAN2")];
    }
}
