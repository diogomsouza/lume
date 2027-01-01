using System.IO;
using HidSharp;
using HidSharp.Reports;
using Lume.Lighting.Animation;
using Lume.Lighting.Profiles;
using Lume.Shared;

namespace Lume.Lighting.Usb;

// The zero value remains compatible with the original ASUS animation summary.
internal enum LightingSupport : byte { Full, ZoneColor, BasicEffects }

internal interface ILightingPort : IDisposable
{
    void GetFeature(byte[] report);

    void SetFeature(byte[] report);

    void Exchange(byte[] request, byte[] response);
}

internal sealed class HidPort(HidStream stream) : ILightingPort
{
    private readonly HidStream stream = stream;

    public void GetFeature(byte[] report) => this.stream.GetFeature(report);

    public void SetFeature(byte[] report) => this.stream.SetFeature(report);

    public void Exchange(byte[] request, byte[] response)
    {
        this.stream.Write(request);

        if (this.stream.Read(response) != response.Length || response[0] != 0)
        {
            throw LightingError.Io("UsbReply");
        }
    }

    public void Dispose() => this.stream.Dispose();
}

internal abstract class UsbLighting(ILightingPort port, int count, string description, bool singleColor = false) : IDisposable
{
    protected ILightingPort Port { get; } = port;

    public int Count { get; } = count;

    public string Description { get; } = description;

    public LightingSupport Support { get; protected init; } = LightingSupport.Full;

    private PixelSource[] sources = [];

    public static UsbLighting Open(BoardInfo board)
    {
        int vendor = board.Vendor switch
        {
            BoardVendor.Gigabyte => 0x048D,
            BoardVendor.Msi => 0x1462,
            BoardVendor.AsRock => 0x26CE,
            _ => throw LightingError.Unsupported("UsbUnavailable", board.Model)
        };

        var matches = DeviceList.Local.GetHidDevices(vendor).Where(device => SupportedProduct(board, device.ProductID) && Compatible(board.Vendor, device)).Take(2).ToArray();

        if (matches.Length == 0)
        {
            // A USB controller may still be coming online after resume.
            throw LightingError.Io("UsbUnavailable", board.Model);
        }

        if (matches.Length > 1)
        {
            throw LightingError.Unsupported("UsbUnavailable", board.Model);
        }

        var stream = matches[0].Open();

        try
        {
            stream.ReadTimeout = 600;
            stream.WriteTimeout = 600;

            return Probe(board, matches[0].ProductID, new HidPort(stream));
        }
        catch
        {
            stream.Dispose();

            throw;
        }
    }

    // Filter by controller family before opening a handle or sending any query.
    private static bool SupportedProduct(BoardInfo board, int product) => board.Vendor switch
    {
        BoardVendor.Gigabyte => product == 0x5702,
        BoardVendor.Msi => Mystic.Matches(board.Product, product),
        BoardVendor.AsRock => product == 0x01A2,
        _ => false
    };

    private static bool Compatible(BoardVendor vendor, HidDevice device)
    {
        var items = device.GetReportDescriptor().DeviceItems;

        return items
            .Any(item =>
        {
            bool Has(ReportType type, int id, int size) =>
                item.Reports.Any(report => report.ReportType == type && report.ReportID == id && report.Length == size);

            return vendor switch
            {
                BoardVendor.Gigabyte => item.Usages.GetAllValues().Contains(0xFF8900CCu) &&
                    Has(ReportType.Feature, 0xCC, 64) && device.GetMaxFeatureReportLength() == 64,
                BoardVendor.Msi => Has(ReportType.Feature, 0x52, 185) &&
                    ((Mystic.ZoneBased(device.ProductID) && device.GetMaxFeatureReportLength() == 185) ||
                     (Has(ReportType.Feature, 0x53, 725) && device.GetMaxFeatureReportLength() == 725)),
                BoardVendor.AsRock => Has(ReportType.Input, 0, 65) && Has(ReportType.Output, 0, 65) &&
                    device.GetMaxInputReportLength() == 65 && device.GetMaxOutputReportLength() == 65,
                _ => false
            };
        });
    }

    internal static UsbLighting Probe(BoardInfo board, int product, ILightingPort port)
    {
        if (!SupportedProduct(board, product))
        {
            throw LightingError.Unsupported("UsbUnavailable", board.Model);
        }

        return board.Vendor switch
        {
            BoardVendor.Gigabyte => Fusion.Detect(port, board.Product),
            BoardVendor.Msi => Mystic.Detect(port, product),
            BoardVendor.AsRock => Polychrome.Detect(port, board.Product),
            _ => throw LightingError.Unsupported("UsbUnavailable", board.Model)
        };
    }

    public void Start(LightingSetup setup)
    {
        setup.CheckCount(this.Count);

        this.sources = Enumerable.Range(0, this.Count).Select(i => new PixelSource(setup.ForHeader(i), singleColor ? 1 : LightAnimation.Pixels)).ToArray();

        this.Begin(setup);
        this.Render(0);
    }

    protected virtual void Begin(LightingSetup setup)
    {
    }

    public int Render(double seconds)
    {
        int changes = 0;

        for (int i = 0; i < this.sources.Length; i++)
        {
            if (this.sources[i].Update(seconds))
            {
                changes |= 1 << i;
            }
        }

        return changes == 0 ? 0 : this.Send(changes);
    }

    protected int Color(int channel, int led)
    {
        int[] pixels = this.sources[channel].Pixels;

        return pixels[led % pixels.Length];
    }

    protected abstract int Send(int changes);

    public void Dispose() => this.Port.Dispose();

    private sealed class PixelSource(Profile profile, int length)
    {
        private readonly Profile profile = profile;
        private readonly LightAnimation? animation = profile.Streaming ? new LightAnimation(profile) : null;
        private readonly int[] previous = new int[length];
        private bool initialized;

        internal int[] Pixels { get; } = new int[length];

        internal bool Update(double seconds)
        {
            if (this.animation != null)
            {
                this.animation.Render(seconds, this.Pixels);
            }
            else
            {
                double phase = seconds * (this.profile.Speed switch { 255 => 0.007, 1 => 0.028, _ => 0.014 }) / 0.065 % 1;
                double brightness = this.profile.Mode switch
                {
                    2 => 0.59 + 0.41 * Math.Cos(phase * Math.Tau),
                    3 => phase < 0.5 ? 1 : 0.15,
                    _ => 1
                };

                int rgb = this.profile.R << 16 | this.profile.G << 8 | this.profile.B;

                Array.Fill(this.Pixels, this.profile.Enabled ? LightAnimation.Mix(0, rgb, brightness) : 0);
            }

            if (this.initialized && this.previous.AsSpan().SequenceEqual(this.Pixels))
            {
                return false;
            }

            this.initialized = true;
            this.Pixels.CopyTo(this.previous, 0);

            return true;
        }
    }
}
