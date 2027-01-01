using System.ComponentModel;
using Lume.Shared;
using static Lume.Localization.Localizer;

namespace Lume.ServiceClient;

internal sealed class TemperatureRow(TemperatureSample sample) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public TemperatureKind Kind { get; } = sample.Kind;

    public int Index { get; } = sample.Index;

    public string Name { get; } = sample.Name;

    public bool IsCore => this.Kind is TemperatureKind.PerformanceCore or TemperatureKind.EfficiencyCore or TemperatureKind.Core;

    public string Section => this.Kind switch
    {
        TemperatureKind.Memory => T("Memory"),
        TemperatureKind.Ssd or TemperatureKind.Drive => T("Storage"),
        TemperatureKind.PerformanceCore => T("Performance"),
        TemperatureKind.EfficiencyCore => T("Efficiency"),
        TemperatureKind.Core => T("Cores"),
        _ => T("Processor")
    };

    public string Label => this.Kind switch
    {
        TemperatureKind.Package => this.Name == "CPU Package" ? T("CpuPackage") : this.Name.Replace("Core ", "CPU "),
        TemperatureKind.Hottest => T("HottestCore"),
        TemperatureKind.Average => T("AverageCore"),
        TemperatureKind.Memory => T("Module", this.Index + 1),
        TemperatureKind.Core => T("CpuCore", this.Name[(this.Name.LastIndexOf(' ') + 1)..]),
        TemperatureKind.Ssd => $"SSD  ·  {this.DriveName}",
        TemperatureKind.Drive => this.DriveName,
        _ => this.Name
    };

    private string DriveName => this.Name == $"Drive {this.Index}" ? T("Drive", this.Index) : this.Name;

    public double? Current { get; private set; }

    public double Minimum { get; private set; } = sample.Value;

    public double Maximum { get; private set; } = sample.Value;

    public string CurrentText => this.Current.HasValue ? $"{this.Current:0.#} °C" : "—";

    public string MinimumText => $"{this.Minimum:0.#} °C";

    public string MaximumText => $"{this.Maximum:0.#} °C";

    internal void Update(double? value)
    {
        if (value == this.Current)
        {
            return;
        }

        this.Current = value;

        if (value.HasValue)
        {
            this.Minimum = Math.Min(this.Minimum, value.Value);
            this.Maximum = Math.Max(this.Maximum, value.Value);
        }

        this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }
}
