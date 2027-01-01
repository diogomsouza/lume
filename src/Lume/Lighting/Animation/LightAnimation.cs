using Lume.Lighting.Profiles;

namespace Lume.Lighting.Animation;

public sealed class LightAnimation
{
    // Relative fan angles viewed from the front. Each pulse lasts about two frames at 30 Hz.
    private static readonly (int Start, int Position)[] flashes =
    [
        (16, 3), (53, 1), (55, 6), (61, 2), (63, 6), (82, 7), (92, 3),
        (127, 2), (129, 4), (133, 1), (141, 5), (143, 7), (145, 7), (147, 1),
        (160, 4), (184, 7), (186, 2), (188, 5), (223, 5), (243, 1), (248, 0),
        (252, 0), (256, 4), (270, 0)
    ];

    public const int Pixels = 8;
    private readonly int[] colors;
    private readonly byte mode;
    private readonly double rate;
    private readonly int holdSeconds;
    private readonly int fadeSeconds;

    public LightAnimation(Profile profile)
    {
        this.colors = profile.ActivePalette!.Colors;
        this.mode = profile.Mode;
        this.holdSeconds = profile.StarHoldSeconds;
        this.fadeSeconds = profile.StarFadeSeconds;
        this.rate = profile.Speed switch { 255 => 0.4, 1 => 1.0, _ => 0.67 };
    }

    public void Render(double seconds, Span<int> pixels)
    {
        if (this.mode == 13)
        {
            this.Lightning(seconds, pixels);

            return;
        }

        double time = seconds * this.rate;

        if (this.mode == 4)
        {
            pixels.Fill(this.Blend(time / 2.5));

            return;
        }

        for (int pixel = 0; pixel < pixels.Length; pixel++)
        {
            double phase = (double)pixel / pixels.Length + time / 4.5;
            pixels[pixel] = this.Blend(phase * this.colors.Length);
        }
    }

    private int Blend(double index)
    {
        int start = (int)index;
        int first = this.colors[start % this.colors.Length];
        int second = this.colors[(start + 1) % this.colors.Length];

        return Mix(first, second, index - start);
    }

    public static int Mix(int first, int second, double amount)
    {
        int Channel(int shift)
        {
            int a = (first >> shift) & 255;
            int b = (second >> shift) & 255;

            return (int)Math.Round(a + (b - a) * amount) << shift;
        }

        return Channel(16) | Channel(8) | Channel(0);
    }

    private void Lightning(double seconds, Span<int> pixels)
    {
        double period = this.holdSeconds + this.fadeSeconds;
        int pair = (int)(seconds / period) % (this.colors.Length / 2) * 2;
        int background = this.colors[pair];
        int bolt = this.colors[pair + 1];
        double elapsed = seconds % period;

        if (this.colors.Length > 2 && this.fadeSeconds > 0 && elapsed > this.holdSeconds)
        {
            int next = (pair + 2) % this.colors.Length;
            double progress = (elapsed - this.holdSeconds) / this.fadeSeconds;
            background = Mix(background, this.colors[next], progress);
            bolt = Mix(bolt, this.colors[next + 1], progress);
        }

        pixels.Fill(background);

        // Speed only affects the flash rate, which stays constant as pairs change.
        int frame = (int)(seconds * this.rate * 30);
        int loop = frame / 281;
        int offset = frame % 281;

        for (int index = 0; index < flashes.Length; index++)
        {
            var flash = flashes[index];
            int age = offset - flash.Start;

            if (age < 0)
            {
                break;
            }

            if (age > 1)
            {
                continue;
            }

            int position = (flash.Position * pixels.Length / 8 + loop * 3) % pixels.Length;
            pixels[position] = age == 0 ? bolt : Mix(background, bolt, 0.88);

            if (pixels.Length == 1)
            {
                break;
            }

            int halo = Mix(background, bolt, age == 0 ? 0.23 : 0.12);
            pixels[(position + pixels.Length - 1) % pixels.Length] = halo;
            pixels[(position + 1) % pixels.Length] = halo;
            break;
        }
    }
}
