using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lume.Lighting.Animation;
using Lume.Lighting.Profiles;

namespace Lume.Controls;

public sealed class FanPreview : FrameworkElement
{
    private const int Size = 512;
    private const int Sectors = 256;
    private readonly WriteableBitmap fan = new(Size, Size, 96, 96, PixelFormats.Bgra32, null);
    private readonly byte[] frame = new byte[Size * Size * 4];
    private readonly byte[] sectors = new byte[Size * Size];
    private readonly byte[] baseLight = new byte[Size * Size];
    private readonly byte[] intensity = new byte[Size * Size];
    private readonly Color[] lights = new Color[Sectors];
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(65) };
    private Profile? state;
    private double phase;
    private readonly Stopwatch previewClock = new();
    private readonly int[] pixels = new int[LightAnimation.Pixels];
    private LightAnimation? animation;
    private readonly RotateTransform rotor = new();
    private double rotation;

    public FanPreview()
    {
        this.PrepareFan();

        this.timer.Tick += (_, _) =>
        {
            this.phase += this.state?.Speed switch { 255 => 0.007, 1 => 0.028, _ => 0.014 };
            this.phase %= 1;
            this.InvalidateVisual();
        };

        this.IsVisibleChanged += (_, _) =>
        {
            this.UpdateTimer();
            this.UpdateRotation();
        };

        this.Unloaded += (_, _) => this.timer.Stop();
    }

    public void Show(Profile profile)
    {
        this.state = profile;
        this.phase = 0;
        this.previewClock.Restart();

        this.animation = profile.Streaming ? new LightAnimation(profile) : null;

        this.timer.Interval = TimeSpan.FromMilliseconds(this.animation == null ? 65 : 33);
        this.UpdateTimer();
        this.InvalidateVisual();
    }

    private void UpdateTimer()
    {
        this.timer.IsEnabled = this.IsVisible && this.state is { Enabled: true, Mode: not 1 };
    }

    internal void SetRotation(double speed)
    {
        if (this.rotation != speed)
        {
            this.rotation = speed;
            this.UpdateRotation();
        }
    }

    private void UpdateRotation()
    {
        double angle = this.rotor.Angle % 360;

        this.rotor.BeginAnimation(RotateTransform.AngleProperty, null);

        if (this.IsVisible && this.rotation > 0 && SystemParameters.ClientAreaAnimation)
        {
            var animation = new DoubleAnimation(angle, angle + 360, TimeSpan.FromSeconds(5.5 / this.rotation))
            {
                RepeatBehavior = RepeatBehavior.Forever
            };

            this.rotor.BeginAnimation(RotateTransform.AngleProperty, animation);
        }

        this.InvalidateVisual();
    }

    public static Color Hue(double fraction)
    {
        double sector = (fraction - Math.Floor(fraction)) * 6;
        byte up = (byte)(255 * (sector % 1));
        byte down = (byte)(255 - up);

        return (int)sector switch
        {
            0 => Color.FromRgb(255, up, 0),
            1 => Color.FromRgb(down, 255, 0),
            2 => Color.FromRgb(0, 255, up),
            3 => Color.FromRgb(0, down, 255),
            4 => Color.FromRgb(up, 0, 255),
            _ => Color.FromRgb(255, 0, down)
        };
    }

    private Color Light(double position)
    {
        var profile = this.state!;

        if (!profile.Enabled)
        {
            return Colors.Black;
        }

        if (this.animation != null)
        {
            double point = position * this.pixels.Length;
            int index = (int)point;
            int rgb = LightAnimation.Mix(this.pixels[index % this.pixels.Length], this.pixels[(index + 1) % this.pixels.Length], point - index);

            return LightingColors.FromRgb(rgb);
        }

        var color = profile.ToColor();

        double brightness = profile.Mode switch
        {
            2 => 0.59 + 0.41 * Math.Cos(this.phase * Math.Tau),
            3 => this.phase < 0.5 ? 1 : 0.15,
            _ => 1
        };

        return Color.FromRgb((byte)(color.R * brightness), (byte)(color.G * brightness), (byte)(color.B * brightness));
    }

    private void PrepareFan()
    {
        var image = new BitmapImage();

        image.BeginInit();

        image.UriSource = new Uri("pack://application:,,,/Lume;component/Assets/Fan.png");
        image.DecodePixelWidth = Size;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();

        var source = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);

        source.CopyPixels(this.frame, Size * 4, 0);

        // The artwork uses blue light. Separate the colored reflection from the metal once,
        // preserving each pixel's alpha channel and angular position.
        for (int i = 0; i < this.sectors.Length; i++)
        {
            int x = i % Size - Size / 2;
            int y = i / Size - Size / 2;
            this.sectors[i] = (byte)((int)(Math.Atan2(y, x) / Math.Tau * Sectors + Sectors) % Sectors);
            int blue = this.frame[i * 4];
            int red = this.frame[i * 4 + 2];
            int metal = red + Math.Max(0, blue - red) / 6;

            if (x * x + y * y > Size * Size * 0.15 && blue > 180)
            {
                metal = Math.Min(metal, 18);
            }

            this.baseLight[i] = (byte)metal;
            this.intensity[i] = (byte)Math.Max(0, blue - metal);
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (this.state is null)
        {
            return;
        }

        this.animation?.Render(this.previewClock.Elapsed.TotalSeconds, this.pixels);
        bool changed = false;

        for (int i = 0; i < Sectors; i++)
        {
            var light = this.Light((double)i / Sectors);
            changed |= light != this.lights[i];
            this.lights[i] = light;
        }

        if (changed)
        {
            for (int i = 0; i < this.sectors.Length; i++)
            {
                var light = this.lights[this.sectors[i]];
                int metal = this.baseLight[i];
                int amount = this.intensity[i];
                this.frame[i * 4] = (byte)(metal + light.B * amount / 255);
                this.frame[i * 4 + 1] = (byte)(metal + light.G * amount / 255);
                this.frame[i * 4 + 2] = (byte)(metal + light.R * amount / 255);
            }

            this.fan.WritePixels(new Int32Rect(0, 0, Size, Size), this.frame, Size * 4, 0);
        }

        var bounds = new Rect(this.RenderSize);

        dc.DrawImage(this.fan, bounds);

        if (this.rotor.HasAnimatedProperties)
        {
            // Only the hub rotates. The ring's phase is independent of the ARGB effect.
            this.rotor.CenterX = bounds.Width * 0.497;
            this.rotor.CenterY = bounds.Height * 0.494;
            double radius = bounds.Width * 0.395;

            dc.PushClip(new EllipseGeometry(new Point(this.rotor.CenterX, this.rotor.CenterY), radius, radius));
            dc.PushTransform(this.rotor);
            dc.DrawImage(this.fan, bounds);
            dc.Pop();
            dc.Pop();
        }
    }
}
