using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Lume.ServiceClient;

namespace Lume.Tray;

internal sealed partial class TemperatureIcon(NotifyIcon tray, Icon logo) : IDisposable
{
    private readonly NotifyIcon tray = tray;
    private readonly Icon logo = logo;
    private Icon? current;
    private int? displayed;

    [LibraryImport("user32.dll")]
    private static partial int DestroyIcon(nint icon);

    internal void Update(TemperatureMonitor monitor, bool showCpuTemperature)
    {
        int? value = showCpuTemperature ? monitor.Cpu : null;

        if (this.displayed != value)
        {
            var previous = this.current;

            try
            {
                this.current = value is int degrees ? Draw(degrees) : null;
            }
            catch (Exception error) when (error is ExternalException or ArgumentException)
            {
                this.current = null;
            }

            this.tray.Icon = this.current ?? this.logo;
            this.displayed = this.current == null ? null : value;
            previous?.Dispose();
        }

        var text = monitor.Cpu == null ? Localization.Localizer.T("AppTitle") :
            $"Lume · CPU {TemperatureMonitor.Display(monitor.Cpu)}\nRAM {TemperatureMonitor.Display(monitor.Ram)}  ·  SSD {TemperatureMonitor.Display(monitor.Ssd)}";

        if (this.tray.Text != text)
        {
            this.tray.Text = text;
        }
    }

    internal static Icon Draw(int degrees)
    {
        const int size = 32;
        using var bitmap = new Bitmap(size, size);

        using (var g = Graphics.FromImage(bitmap))
        {
            using (var digits = new GraphicsPath())
            {
                using (var background = new SolidBrush(Color.FromArgb(17, 25, 34)))
                {
                    using (var foreground = new SolidBrush(Color.FromArgb(104, 240, 199)))
                    {
                        using (var font = new FontFamily("Segoe UI"))
                        {
                            using (var format = StringFormat.GenericTypographic)
                            {
                                g.SmoothingMode = SmoothingMode.AntiAlias;
                                g.FillRoundedRectangle(background, new Rectangle(0, 0, size, size), new Size(6, 6));
                                digits.AddString(degrees.ToString(CultureInfo.InvariantCulture), font, (int)FontStyle.Bold, 32, PointF.Empty, format);

                                var bounds = digits.GetBounds();
                                float width = degrees < 10 ? 14 : 29;
                                using var scale = new Matrix();

                                scale.Translate((size - width) / 2, 5);
                                scale.Scale(width / bounds.Width, 22 / bounds.Height);
                                scale.Translate(-bounds.X, -bounds.Y);
                                digits.Transform(scale);
                                g.FillPath(foreground, digits);
                            }
                        }
                    }
                }
            }
        }

        // FromHandle does not take ownership of the HICON created by GetHicon.
        nint handle = bitmap.GetHicon();

        try
        {
            using var borrowed = Icon.FromHandle(handle);

            return (Icon)borrowed.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    public void Dispose() => this.current?.Dispose();
}
