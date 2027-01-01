using Lume.Lighting.Aura;
using Lume.Lighting.Profiles;

namespace Lume.Lighting.Animation;

public sealed class HeaderAnimation
{
    private readonly LightAnimation animation;
    private readonly byte[][] frames;
    private readonly int[] pixels = new int[LightAnimation.Pixels];
    private readonly int[] last = new int[LightAnimation.Pixels];
    private bool initialized;

    internal HeaderAnimation(ArgbHeader header, Profile output)
    {
        this.animation = new LightAnimation(output);
        this.frames = AuraProtocol.CreateFrames(header);
    }

    public byte[][] Render(double seconds)
    {
        this.animation.Render(seconds, this.pixels);

        if (this.initialized && this.pixels.AsSpan().SequenceEqual(this.last))
        {
            return [];
        }

        AuraProtocol.FillFrames(this.frames, this.pixels);
        this.pixels.CopyTo(this.last, 0);

        this.initialized = true;

        return this.frames;
    }
}
