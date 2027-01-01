using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Lume.Localization.Localizer;

namespace Lume.Controls;

public partial class SecondsInput : UserControl
{
    private int minimum;
    private int maximum;
    private int lastValid;

    public int? Seconds { get; private set; }

    public event Action? Changed;

    public SecondsInput()
    {
        this.InitializeComponent();
    }

    public void Configure(string label, int minimum, int maximum, int seconds)
    {
        this.minimum = minimum;
        this.maximum = maximum;
        this.UpdateLabel(label);

        this.Number.Text = seconds.ToString(CultureInfo.InvariantCulture);
    }

    internal void UpdateLabel(string label)
    {
        string range = T("TimeRange", label, this.minimum, this.maximum);
        this.ToolTip = range;
        AutomationProperties.SetName(this.Number, range);
        AutomationProperties.SetName(this.Decrease, T("Decrease", label));
        AutomationProperties.SetName(this.Increase, T("Increase", label));
    }

    private void Edit(object sender, TextChangedEventArgs e)
    {
        if (int.TryParse(this.Number.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) &&
            value >= this.minimum &&
            value <= this.maximum)
        {
            this.lastValid = value;
            this.Seconds = value;
            this.Frame.ClearValue(Border.BorderBrushProperty);
        }
        else
        {
            this.Seconds = null;
            this.Frame.BorderBrush = Brushes.LightCoral;
        }

        this.Decrease.IsEnabled = this.Seconds != this.minimum;
        this.Increase.IsEnabled = this.Seconds != this.maximum;
        this.Changed?.Invoke();
    }

    private void Step(object sender, RoutedEventArgs e)
    {
        this.Adjust(sender == this.Increase ? 1 : -1);
    }

    private void HandleKey(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Up or Key.Down)
        {
            this.Adjust(e.Key == Key.Up ? 1 : -1);

            e.Handled = true;
        }
    }

    private void Adjust(int delta)
    {
        int value = Math.Clamp(this.lastValid + delta, this.minimum, this.maximum);
        this.Number.Text = value.ToString(CultureInfo.InvariantCulture);
        this.Number.SelectAll();
    }
}
