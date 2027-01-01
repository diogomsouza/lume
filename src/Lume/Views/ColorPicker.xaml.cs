using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Lume.Controls;

namespace Lume.Views;

public partial class ColorPicker : Window
{
    private double hue;
    private double saturation;
    private double value;
    private bool updating;

    public Color SelectedColor { get; private set; }

    public ColorPicker(Color initial)
    {
        this.InitializeComponent();

        this.Loaded += (_, _) => this.Hex.Text = $"#{initial.R:X2}{initial.G:X2}{initial.B:X2}";
    }

    private void EditHex(object sender, TextChangedEventArgs e)
    {
        if (this.updating)
        {
            return;
        }

        string hex = this.Hex.Text.Trim().TrimStart('#');

        if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            this.Accept.IsEnabled = false;

            return;
        }

        var color = System.Drawing.Color.FromArgb(rgb);
        this.SelectedColor = Color.FromRgb(color.R, color.G, color.B);
        this.hue = color.GetHue() / 360.0;
        double max = Math.Max(color.R, Math.Max(color.G, color.B));
        double min = Math.Min(color.R, Math.Min(color.G, color.B));
        this.saturation = max == 0 ? 0 : (max - min) / max;
        this.value = max / 255;
        this.UpdatePreview();
    }

    private void UpdatePreview()
    {
        this.Field.Background = new SolidColorBrush(FanPreview.Hue(this.hue));
        Canvas.SetLeft(this.Marker, this.saturation * this.Field.ActualWidth - 7);
        Canvas.SetTop(this.Marker, (1 - this.value) * this.Field.ActualHeight - 7);
        Canvas.SetLeft(this.HueMarker, this.hue * this.HueBar.ActualWidth - 4);

        this.Selected.Background = new SolidColorBrush(this.SelectedColor);
        this.Accept.IsEnabled = true;
    }

    private void Start(object sender, MouseButtonEventArgs e)
    {
        ((Grid)sender).CaptureMouse();
        this.Drag(sender, e);
    }

    private void End(object sender, MouseButtonEventArgs e)
    {
        ((Grid)sender).ReleaseMouseCapture();
    }

    private void Drag(object sender, MouseEventArgs e)
    {
        var grid = (Grid)sender;

        if (!grid.IsMouseCaptured)
        {
            return;
        }

        var point = e.GetPosition(grid);
        double x = Math.Clamp(point.X / grid.ActualWidth, 0, 1);

        if (grid == this.HueBar)
        {
            this.hue = x;
        }
        else
        {
            this.saturation = x;
            this.value = Math.Clamp(1 - point.Y / grid.ActualHeight, 0, 1);
        }

        var color = FanPreview.Hue(this.hue);
        byte Channel(byte component) => (byte)Math.Round(this.value * (255 - this.saturation * (255 - component)));
        this.SelectedColor = Color.FromRgb(Channel(color.R), Channel(color.G), Channel(color.B));
        this.updating = true;
        this.Hex.Text = $"#{this.SelectedColor.R:X2}{this.SelectedColor.G:X2}{this.SelectedColor.B:X2}";
        this.updating = false;
        this.UpdatePreview();
    }

    private void Cancel(object sender, RoutedEventArgs e)
    {
        this.DialogResult = false;
    }

    private void Confirm(object sender, RoutedEventArgs e)
    {
        this.DialogResult = true;
    }
}
