using System.Windows;
using Lume.Lighting;
using Lume.Shared;
using static Lume.Localization.Localizer;

namespace Lume.Views;

internal static class FanHeaders
{
    internal static bool SharedCpu => Playback.Board.Vendor == BoardVendor.Asus;

    internal static string Cpu => Playback.Board.Vendor is BoardVendor.Msi or BoardVendor.AsRock ? "CPU_FAN1" : "CPU_FAN";

    internal static string Case => Playback.Board.Vendor is BoardVendor.Gigabyte or BoardVendor.Msi ? "SYS" : "CHA";
}

public partial class FanEditor : Window
{
    private sealed class Row(int index, FanMode profile, bool available)
    {
        public Visibility Choices => available ? Visibility.Visible : Visibility.Collapsed;

        public Visibility ReadOnly => available ? Visibility.Collapsed : Visibility.Visible;

        public string Name => index == 0 ? T("Processor") : T("Case", index);

        public string Header => index == 0
            ? (available && FanHeaders.SharedCpu ? "CPU_FAN + CPU_OPT" : FanHeaders.Cpu)
            : $"{FanHeaders.Case}_FAN{index}";

        public string Icon => index == 0
            ? "M4,4 H20 V20 H4 Z M8,8 H16 V16 H8 Z M8,1 V4 M16,1 V4 M8,20 V23 M16,20 V23 M1,8 H4 M1,16 H4 M20,8 H23 M20,16 H23"
            : "M15,12 A3,3 0 1 1 14.99,12 M10,10 C4,1 19,-2 16,6 L14,10 M15,12 C26,10 23,24 17,19 L13,15 M11,15 C8,26 -3,16 4,13 L9,12";

        public bool Normal { get; set; } = profile == FanMode.Normal;

        public bool Turbo { get; set; } = profile == FanMode.Turbo;

        public bool Full { get; set; } = profile == FanMode.Full;

        public FanMode Selected => !available ? FanMode.Normal : this.Full ? FanMode.Full : this.Turbo ? FanMode.Turbo : FanMode.Normal;
    }

    private readonly Row[] rows;

    internal FanEditor(FanPlan plan, int channels)
    {
        this.InitializeComponent();

        if (channels != 7)
        {
            this.CpuHint.Text = T("PartialTip");
        }
        else if (!FanHeaders.SharedCpu)
        {
            this.CpuHint.Text = T("CpuSeparate");
        }

        this.rows = Enumerable.Range(0, 3).Select(i => new Row(i, plan[i], (channels & (1 << i)) != 0)).ToArray();
        this.Rows.ItemsSource = this.rows;
    }

    internal FanPlan Profiles => new(this.rows[0].Selected, this.rows[1].Selected, this.rows[2].Selected);

    private void Apply(object sender, RoutedEventArgs e)
    {
        this.DialogResult = true;
    }
}
