using Lume.Lighting.Profiles;

namespace Lume.Lighting.Usb;

// ASRock USB Polychrome, not the older SMBus controller. Location 7 is an
// audio zone on some boards, so use only layouts with three ADDR_LED headers.
internal sealed class Polychrome : UsbLighting
{
    private readonly byte[] lengths;
    private readonly byte enabled;
    private readonly byte swap;
    private readonly byte[] request = new byte[65];
    private readonly byte[] response = new byte[65];
    private readonly int[] offsets = new int[3];
    private byte[] frame = [];
    private bool direct;

    private Polychrome(
        ILightingPort port,
        byte[] lengths,
        byte enabled,
        byte swap,
        int count)
        : base(port, count, $"ASRock Polychrome · 26CE:01A2\nADDR_LED · {count}")
    {
        this.lengths = lengths;
        this.enabled = enabled;
        this.swap = swap;
    }

    internal static bool Supports(string model) => model is "B850M STEEL LEGEND WIFI" or "X870 STEEL LEGEND WIFI" or
        "X870E TAICHI" or "X870E TAICHI LITE" or "X870E NOVA WIFI" or "B650M PRO RS" or "B650M PRO RS WIFI";

    private static int Zone(int channel) => channel == 2 ? 7 : channel + 2;

    private static byte[] Query(ILightingPort port, byte command, byte selector)
    {
        var request = new byte[65];
        var reply = new byte[65];
        request[1] = command;
        request[3] = selector;
        port.Exchange(request, reply);

        // HidSharp includes the zero report ID on input.
        return reply[1..];
    }

    internal static Polychrome Detect(ILightingPort port, string model)
    {
        byte[] lengths = Query(port, 0x14, 2)[4..12];
        byte swap = Query(port, 0x14, 3)[4];
        byte enabled = Query(port, 0x14, 1)[4];

        if (!Supports(model) ||
            (enabled & 0x0C) != 0x0C ||
            lengths[2] is 0 or 0x1E ||
            lengths[3] is 0 or 0x1E ||
            lengths.Any(n => n > 100) ||
            !lengths.AsSpan().SequenceEqual(Query(port, 0x14, 2).AsSpan(4, 8)) ||
            swap != Query(port, 0x14, 3)[4] ||
            enabled != Query(port, 0x14, 1)[4])
        {
            throw LightingError.Unsupported("UsbLayout");
        }

        int count = (enabled & 0x80) != 0 && lengths[7] is not (0 or 0x1E) ? 3 : 2;

        return new Polychrome(port, lengths, enabled, swap, count);
    }

    protected override void Begin(LightingSetup setup)
    {
        this.direct = setup.Streaming;

        if (!this.direct)
        {
            for (int i = 0; i < this.Count; i++)
            {
                Profile output = setup.ForHeader(i);
                int zone = Zone(i);
                bool rgb = (this.swap & (1 << zone)) != 0;
                this.request[1] = 0x10;
                this.request[3] = (byte)zone;
                this.request[4] = output.Enabled ? output.Mode : (byte)0;
                this.request[5] = rgb ? output.R : output.G;
                this.request[6] = rgb ? output.G : output.R;
                this.request[7] = output.B;
                this.request[8] = output.Speed switch { 255 => 255, 1 => 0, _ => 224 };
                this.request[9] = 255;
                this.Port.Exchange(this.request, this.response);
            }

            return;
        }

        // Direct packets include every zone. Do not rewrite the board's swap
        // calibration, or replace an unrelated running effect with a flat color.
        if ((this.enabled & this.swap) != 0)
        {
            throw LightingError.Unsupported("UsbLayout");
        }

        int used = 0;
        int capacity = 8;
        var fixedColors = new List<(int Offset, int Count, byte[] Color)>();

        for (int zone = 0; zone < 8; zone++)
        {
            int length = this.lengths[zone];

            if ((this.enabled & (1 << zone)) == 0 || length is 0 or 0x1E)
            {
                continue;
            }

            if (zone is 2 or 3 or 7)
            {
                this.offsets[zone == 7 ? 2 : zone - 2] = used;
                capacity += 100;
            }
            else
            {
                var info = Query(this.Port, 0x11, (byte)zone);

                if (info[3] != zone || info[4] > 1 || info.AsSpan().IndexOfAnyExcept((byte)0) < 0)
                {
                    throw LightingError.Unsupported("UsbLayout");
                }

                if (info[4] == 1)
                {
                    fixedColors.Add((used, length, info[5..8]));
                }

                capacity += length;
            }

            used += length;
        }

        this.frame = new byte[capacity * 3];

        foreach (var entry in fixedColors)
        {
            for (int i = 0; i < entry.Count; i++)
            {
                entry.Color.CopyTo(this.frame, (entry.Offset + i) * 3);
            }
        }
    }

    protected override int Send(int changes)
    {
        if (!this.direct)
        {
            return 0;
        }

        for (int channel = 0; channel < this.Count; channel++)
        {
            for (int i = 0; i < this.lengths[Zone(channel)]; i++)
            {
                int offset = (this.offsets[channel] + i) * 3;
                int color = this.Color(channel, i);
                this.frame[offset] = (byte)(color >> 8);
                this.frame[offset + 1] = (byte)(color >> 16);
                this.frame[offset + 2] = (byte)color;
            }
        }

        int sent = 0;
        int cursor = 0;

        while (cursor < this.frame.Length)
        {
            Array.Clear(this.request);

            this.request[1] = 0x10;
            this.request[3] = 0xFF;
            this.request[4] = cursor == 0 ? (byte)0xE3 : (byte)0xE4;
            this.request[64] = 0x65;

            if (cursor == 0)
            {
                this.request[7] = 0xFF;
            }

            int take = Math.Min(cursor == 0 ? 54 : 57, this.frame.Length - cursor);

            this.frame.AsSpan(cursor, take).CopyTo(this.request.AsSpan(cursor == 0 ? 9 : 5));
            this.Port.Exchange(this.request, this.response);

            cursor += take;
            sent++;
        }

        return sent;
    }
}
