using System.Buffers.Binary;
using Lume.Lighting.Profiles;

namespace Lume.Lighting.Usb;

// IT5702 has two digital channels on these layouts, even when a pair of
// physical connectors shares the same data signal. Preserve the board's calibration.
internal sealed class Fusion : UsbLighting
{
    private readonly int[] counts;
    private readonly byte[] config;
    private readonly byte[] packet = new byte[64];

    private Fusion(ILightingPort port, int[] counts, byte[] config, string labels)
        : base(port, 2, $"Gigabyte IT5702 · 048D:5702\n{labels} · {counts[0]} / {counts[1]} LED")
    {
        this.counts = counts;
        this.config = config;
    }

    // Some boards split the first signal across two sockets. The physical
    // labels are a display hint and never authorize another output.
    private static string Headers(string model) => model switch
    {
        "B650 EAGLE AX" or "B650 AORUS ELITE V2" or "B650 AORUS ELITE AX V2" or "B650 AORUS ELITE AX ICE" => "ARGB_V2_1+3 / ARGB_V2_2",
        _ => "D_LED1 / D_LED2"
    };

    private static byte[] Query(ILightingPort port)
    {
        var info = new byte[64];
        info[0] = 0xCC;
        info[1] = 0x60;
        port.SetFeature(info);

        info[1] = 0;
        port.GetFeature(info);

        return info;
    }

    internal static Fusion Detect(ILightingPort port, string model)
    {
        byte[] info = Query(port);
        uint firmware = BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(4));

        if (info[0] != 0xCC || info[2] != 0 || firmware is 0 or uint.MaxValue)
        {
            throw LightingError.Unsupported("UsbLayout");
        }

        byte[] confirm = Query(port);

        if (confirm[0] != 0xCC ||
            confirm[2] != 0 ||
            !info.AsSpan(4, 5).SequenceEqual(confirm.AsSpan(4, 5)) ||
            !info.AsSpan(44, 8).SequenceEqual(confirm.AsSpan(44, 8)))
        {
            throw LightingError.Unsupported("UsbLayout");
        }

        int[] capacities = [32, 64, 256, 512, 1024];
        var counts = new int[2];

        for (int i = 0; i < 2; i++)
        {
            int code = (info[8] >> (4 * i)) & 15;
            var order = info.AsSpan(44 + 4 * i, 3);

            if (code >= capacities.Length || !order.Contains((byte)0) || !order.Contains((byte)1) || !order.Contains((byte)2))
            {
                throw LightingError.Unsupported("UsbLayout");
            }

            counts[i] = capacities[code];
        }

        return new Fusion(port, counts, info, Headers(model));
    }

    protected override void Begin(LightingSetup setup)
    {
        // Disable hardware effects only on D_LED1 and D_LED2. Never save to flash.
        Array.Clear(this.packet);

        this.packet[0] = 0xCC;
        this.packet[1] = 0x32;
        this.packet[2] = 3;
        this.Port.SetFeature(this.packet);
        Thread.Sleep(50); // Allow the controller to switch to direct output.
    }

    protected override int Send(int changes)
    {
        int sent = 0;

        for (int channel = 0; channel < this.Count; channel++)
        {
            if ((changes & (1 << channel)) == 0)
            {
                continue;
            }

            int calibration = 44 + 4 * channel;

            for (int first = 0; first < this.counts[channel]; first += 19)
            {
                Array.Clear(this.packet);

                this.packet[0] = 0xCC;
                this.packet[1] = (byte)(0x58 + channel);
                BinaryPrimitives.WriteUInt16LittleEndian(this.packet.AsSpan(2), (ushort)(first * 3));

                int size = Math.Min(this.counts[channel] - first, 19);
                this.packet[4] = (byte)(size * 3);

                for (int index = 0; index < size; index++)
                {
                    int color = this.Color(channel, first + index);
                    int offset = 5 + index * 3;
                    this.packet[offset + this.config[calibration]] = (byte)color;
                    this.packet[offset + this.config[calibration + 1]] = (byte)(color >> 8);
                    this.packet[offset + this.config[calibration + 2]] = (byte)(color >> 16);
                }

                this.Port.SetFeature(this.packet);

                sent++;
            }
        }

        return sent;
    }
}
