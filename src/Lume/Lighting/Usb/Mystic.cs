using Lume.Lighting.Profiles;

namespace Lume.Lighting.Usb;

// Mystic Light, 185-byte settings report. The X570 variant handles one
// color per header, while newer variants have a separate pixel report.
// Other generations reuse the same vendor ID with incompatible packet formats.
internal sealed class Mystic : UsbLighting
{
    internal const int ZoneProduct = 0x7C37;
    private readonly byte[] settings;
    private readonly bool zones;
    private readonly byte[] packet = new byte[725];

    private Mystic(ILightingPort port, int id, byte[] settings)
        : base(port, 2, $"MSI Mystic Light · 1462:{id:X4}\n" +
            (id == ZoneProduct ? "JRAINBOW1 / JRAINBOW2" : "ARGB 1 / ARGB 2 · 200 / 240 LED"), id == ZoneProduct)
    {
        this.settings = settings;
        this.zones = id == ZoneProduct;
    }

    internal static int? ProductId(string model) => model switch
    {
        "MPG X570 GAMING PLUS (MS-7C37)" => ZoneProduct,
        "MAG B550 TOMAHAWK (MS-7C91)" => 0x7C91,
        "PRO Z690-A WIFI DDR4 (MS-7D25)" => 0x7D25,
        "PRO B660M-A WIFI DDR4 (MS-7D43)" => 0x7D43,
        "MAG B650 TOMAHAWK WIFI (MS-7D75)" => 0x7D75,
        "MAG B760 TOMAHAWK WIFI (MS-7D96)" => 0x7D96,
        _ => null
    };

    internal static Mystic Detect(ILightingPort port, int id)
    {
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

        return new Mystic(port, id, settings);
    }

    protected override void Begin(LightingSetup setup)
    {
        // Retain the other zones. Only unlink the two ARGB ports from onboard sync.
        this.settings[82] &= 0xF9;
        this.settings[184] = 0; // Volatile update, no flash commit.

        for (int i = 0; i < 2; i++)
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
            for (int channel = 0; channel < 2; channel++)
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

        for (int channel = 0; channel < 2; channel++)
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
