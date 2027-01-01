using Lume.Lighting.Profiles;

namespace Lume.Lighting.Usb;

// Mystic Light, 185-byte settings report. The X570 variant handles one
// color per header, while newer variants have a separate pixel report.
// Other generations reuse the same vendor ID with incompatible packet formats.
internal sealed class Mystic : UsbLighting
{
    internal static bool ZoneBased(int id) => id is 0x7C37 or 0x7C84;

    private readonly byte[] settings;
    private readonly bool zones;
    private readonly byte[] packet = new byte[725];

    private Mystic(ILightingPort port, int id, byte[] settings, int count)
        : base(port, count, $"MSI Mystic Light · 1462:{id:X4}\n" +
            (ZoneBased(id) ? "JRAINBOW1 / JRAINBOW2" : count == 1 ? "ARGB 1 · 200 LED" : "ARGB 1 / ARGB 2 · 200 / 240 LED"), ZoneBased(id))
    {
        this.settings = settings;
        this.zones = ZoneBased(id);
        this.Support = this.zones ? LightingSupport.ZoneColor : LightingSupport.Full;
    }

    // The 185-byte report has two slots even on single-header controllers.
    // Require a known USB layout. Exclude other generations, shared PIDs,
    // firmware-dependent variants and layouts with a third Corsair-style port.
    private static int Headers(int id) => id switch
    {
        0x7C67 or 0x7C82 or 0x7C92 or 0x7C98 or 0x7D14 or 0x7D18 or 0x7D19 or
        0x7D20 or 0x7D29 or 0x7D33 or 0x7D36 or 0x7D40 or 0x7D73 or 0x7E03 => 1,
        0x7C37 or 0x7C84 or 0x7C79 or 0x7C80 or 0x7C81 or 0x7C87 or 0x7C91 or 0x7C94 or 0x7C95 or
        0x7D08 or 0x7D09 or 0x7D15 or 0x7D17 or 0x7D25 or 0x7D37 or 0x7D41 or 0x7D42 or 0x7D43 or
        0x7D46 or 0x7D53 or 0x7D54 or 0x7D59 or 0x7D67 or 0x7D75 or 0x7D76 or 0x7D77 or 0x7D78 or
        0x7D90 or 0x7D96 or 0x7D97 or 0x7D98 or 0x7D99 or 0x7E01 or 0x7E06 or 0x7E30 => 2,
        _ => 0
    };

    internal static bool Matches(string product, int id)
    {
        if (Headers(id) == 0)
        {
            return false;
        }

        // When the board exposes its hardware code, it must agree with USB.
        int offset = product.LastIndexOf("MS-", StringComparison.Ordinal);

        return offset < 0 || (product.Length >= offset + 7 &&
            product.AsSpan(offset + 3, 4).SequenceEqual(id.ToString("X4")) &&
            (product.Length == offset + 7 || !char.IsAsciiLetterOrDigit(product[offset + 7])));
    }

    internal static Mystic Detect(ILightingPort port, int id)
    {
        int count = Headers(id);

        if (count == 0)
        {
            throw LightingError.Unsupported("UsbLayout");
        }

        var settings = new byte[185];
        settings[0] = 0x52;
        port.GetFeature(settings);

        if (settings[0] != 0x52 ||
            settings[31] > 0x25 ||
            settings[42] > 0x25 ||
            settings[184] > 1 ||
            settings.AsSpan(1, 183).IndexOfAnyExcept((byte)0) < 0)
        {
            throw LightingError.Unsupported("UsbLayout");
        }

        var confirm = new byte[185];
        confirm[0] = 0x52;
        port.GetFeature(confirm);

        if (!settings.AsSpan().SequenceEqual(confirm))
        {
            throw LightingError.Unsupported("UsbLayout");
        }

        return new Mystic(port, id, settings, count);
    }

    protected override void Begin(LightingSetup setup)
    {
        // Retain the other zones. Only unlink identified ARGB ports from onboard sync.
        this.settings[82] &= this.Count == 1 ? (byte)0xFD : (byte)0xF9;
        this.settings[184] = 0; // Volatile update, no flash commit.

        for (int i = 0; i < this.Count; i++)
        {
            int offset = 31 + 11 * i;
            this.settings[offset] = this.zones ? (byte)1 : (byte)0x25;
            this.settings[offset + 4] = this.zones ? (byte)0x28 : (byte)0x29;
            this.settings[offset + 8] = 0x80;

            if (!this.zones)
            {
                this.settings[offset + 10] = (byte)(i == 0 ? 200 : 240);
            }
        }

        if (!this.zones)
        {
            this.Port.SetFeature(this.settings);
        }
    }

    protected override int Send(int changes)
    {
        if (this.zones)
        {
            for (int channel = 0; channel < this.Count; channel++)
            {
                int color = this.Color(channel, 0);
                int offset = 32 + channel * 11;
                this.settings[offset] = (byte)(color >> 16);
                this.settings[offset + 1] = (byte)(color >> 8);
                this.settings[offset + 2] = (byte)color;
                this.settings.AsSpan(offset, 3).CopyTo(this.settings.AsSpan(offset + 4));
            }

            this.Port.SetFeature(this.settings);

            return 1;
        }

        int sent = 0;
        this.packet[0] = 0x53;
        this.packet[1] = 0x25;
        this.packet[2] = 4;

        for (int channel = 0; channel < this.Count; channel++)
        {
            if ((changes & (1 << channel)) == 0)
            {
                continue;
            }

            this.packet[3] = (byte)channel;
            int count = channel == 0 ? 200 : 240;

            this.packet.AsSpan(5 + count * 3).Clear();

            for (int i = 0; i < count; i++)
            {
                int color = this.Color(channel, i);
                int offset = 5 + 3 * i;
                this.packet[offset] = (byte)(color >> 16);
                this.packet[offset + 1] = (byte)(color >> 8);
                this.packet[offset + 2] = (byte)color;
            }

            this.Port.SetFeature(this.packet);
            Thread.Sleep(13);

            sent++;
        }

        return sent;
    }
}
