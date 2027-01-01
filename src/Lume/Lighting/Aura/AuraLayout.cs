using System;
using System.IO;
using System.Text;

namespace Lume.Lighting.Aura;

public readonly record struct ArgbHeader(byte Effect, byte Direct, byte Capacity);

public sealed class AuraLayout
{
    public int ProductId { get; }

    public string Firmware { get; }

    public IReadOnlyList<ArgbHeader> Headers { get; }

    public int ColorOffset { get; }

    private AuraLayout(int productId, string firmware, ArgbHeader[] headers, int colorOffset)
    {
        this.ProductId = productId;
        this.Firmware = firmware;
        this.Headers = Array.AsReadOnly(headers);
        this.ColorOffset = colorOffset;
    }

    public static bool IsMotherboard(int productId) => productId is 0x18F3 or 0x1939 or 0x19AF or 0x1AA6 or 0x1BED;

    public bool HasEffect(byte channel) => this.Headers.Any(header => header.Effect == channel);

    public string Description => $"ASUS Aura USB 0B05:{this.ProductId:X4} · {this.Firmware}\n" +
        string.Join("\n", this.Headers
            .Select(header =>
                $"ARGB {header.Direct + 1} · CH {header.Effect} · ≤ {header.Capacity} LED"));

    public static AuraLayout Detect(int productId, Func<byte, byte[]> query, Func<byte, byte[]> describe)
    {
        if (!IsMotherboard(productId))
        {
            throw LightingError.Unsupported("UnsupportedController", productId);
        }

        byte[] version = query(0x82);

        ValidateReply(version, 0x02);

        string firmware = Encoding.ASCII.GetString(version, 2, 16).TrimEnd('\0');

        if (firmware.Length != 15 ||
            firmware[..11] is not ("AULA3-AR32-" or "AULA3-AR36-" or "AULA3-6K75-") ||
            !firmware[11..].All(char.IsAsciiDigit))
        {
            throw LightingError.Unsupported("UnknownFirmware", productId, firmware);
        }

        byte[] config = query(0xB0);

        ValidateReply(config, 0x30);

        int count = config[6];
        int fixedLeds = config[31];

        if (count is < 1 or > 3 || fixedLeds + count > 16)
        {
            throw LightingError.Unsupported("UnsupportedLayout", firmware, count, fixedLeds);
        }

        // Effect channels (0x35) may differ from direct indices (0x40).
        // Type 0x1n identifies fixed lighting. Only 0x2n identifies an ARGB header.
        var headers = new ArgbHeader[count];
        int found = 0;
        int fixedChannels = 0;

        for (byte effect = 0; effect < 16 && found < count; effect++)
        {
            byte[] info = describe(effect);

            ValidateReply(info, 0x31);

            if (info[2] != effect)
            {
                throw LightingError.Io("WrongChannel");
            }

            int type = info[3] & 0xF0;

            if (type == 0x10 && found == 0 && fixedChannels < fixedLeds)
            {
                fixedChannels++;
                continue;
            }

            int direct = info[3] & 0x0F;

            if (type != 0x20 ||
                direct >= count ||
                headers[direct].Capacity != 0 ||
                (fixedLeds > 0 && fixedChannels == 0))
            {
                throw LightingError.Unsupported("AmbiguousMap", firmware, effect);
            }

            byte capacity = info[5];

            if (capacity is 0 or > 120 || config[10 + direct * 6] != capacity)
            {
                throw LightingError.Unsupported("CapacityUnknown", direct + 1, firmware);
            }

            headers[direct] = new ArgbHeader(effect, (byte)direct, capacity);
            found++;
        }

        if (found != count)
        {
            throw LightingError.Unsupported("IncompleteMap", firmware);
        }

        return new AuraLayout(productId, firmware, headers, fixedLeds);
    }

    internal static void ValidateReply(byte[] reply, byte code)
    {
        if (reply.Length != 65 || reply[0] != 0xEC || reply[1] != code)
        {
            throw LightingError.Io("InvalidReport", code);
        }
    }
}
