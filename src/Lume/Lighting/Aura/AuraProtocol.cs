using Lume.Lighting.Animation;
using Lume.Lighting.Profiles;

namespace Lume.Lighting.Aura;

public static class AuraProtocol
{
    public static byte[] Packet(params byte[] payload)
    {
        var packet = new byte[65];
        packet[0] = 0xEC;
        payload.CopyTo(packet, 1);

        return packet;
    }

    public static byte[][] CreateFrames(AuraLayout layout) => layout.Headers.SelectMany(CreateFrames).ToArray();

    internal static byte[][] CreateFrames(ArgbHeader header)
    {
        var reports = new List<byte[]>();

        for (int offset = 0; offset < header.Capacity; offset += 20)
        {
            byte length = (byte)Math.Min(20, header.Capacity - offset);
            bool last = offset + length == header.Capacity;
            byte channel = (byte)(header.Direct | (last ? 0x80 : 0));

            reports.Add(Packet(0x40, channel, (byte)offset, length));
        }

        return reports.ToArray();
    }

    public static void FillFrames(byte[][] reports, ReadOnlySpan<int> pixels)
    {
        foreach (byte[] report in reports)
        {
            int offset = 5;

            for (int pixel = 0; pixel < report[4]; pixel++)
            {
                int rgb = pixels[(report[3] + pixel) % pixels.Length];
                report[offset++] = (byte)(rgb >> 16);
                report[offset++] = (byte)(rgb >> 8);
                report[offset++] = (byte)rgb;
            }
        }
    }

    private static IEnumerable<byte[]> Configure(LightingSetup setup, AuraLayout layout)
    {
        setup.CheckCount(layout.Headers.Count);

        int mask = 0;
        var colors = Packet(0x36);

        foreach (var header in layout.Headers)
        {
            var output = setup.ForHeader(header.Direct);

            if (!output.Enabled || output.Streaming)
            {
                yield return Packet(0x35, header.Effect, 0, 0, 255);
                continue;
            }

            yield return Packet(0x35, header.Effect, 0, 0, output.Mode, output.Direction, output.Speed, 0);
            int slot = layout.ColorOffset + header.Direct;
            mask |= 1 << slot;
            int offset = 5 + slot * 3;
            colors[offset] = output.R;
            colors[offset + 1] = output.G;
            colors[offset + 2] = output.B;
        }

        if (mask != 0)
        {
            colors[2] = (byte)(mask >> 8);
            colors[3] = (byte)mask;
            yield return colors;
        }

        foreach (var header in layout.Headers)
        {
            if (!setup.ForHeader(header.Direct).Enabled)
            {
                foreach (var report in CreateFrames(header))
                {
                    yield return report;
                }
            }
        }
    }

    public static HeaderAnimation[] CreateAnimations(LightingSetup setup, AuraLayout layout)
    {
        setup.CheckCount(layout.Headers.Count);

        return layout.Headers.Where(header => setup.ForHeader(header.Direct).Streaming).Select(header => new HeaderAnimation(header, setup.ForHeader(header.Direct))).ToArray();
    }

    public static IEnumerable<byte[]> Encode(LightingSetup setup, AuraLayout layout) =>
        Encode(setup, layout, CreateAnimations(setup, layout));

    internal static IEnumerable<byte[]> Encode(LightingSetup setup, AuraLayout layout, HeaderAnimation[] animations)
    {
        foreach (var report in Configure(setup, layout))
        {
            yield return report;
        }

        foreach (var animation in animations)
        {
            foreach (var frame in animation.Render(0))
            {
                yield return frame;
            }
        }

        yield return Packet(0x3F, 0x55);
    }
}
