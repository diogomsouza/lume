using Lume.Lighting.Aura;
using Lume.Lighting.Profiles;
using Xunit;

namespace Lume.Tests.Lighting;

public sealed class AuraProtocolTests
{
    // Identification report prefixes for the TUF B860M-PLUS WIFI.
    internal static readonly AuraLayout B860 = AuraLayout.Detect(0x19AF,
        command => command switch
        {
            0x82 => Report("EC0241554C41332D415233322D3033303900"),
            0xB0 => Report("EC3000001E9F03010000783C00010000783C00010000783C0000000000000000030301F4"),
            _ => throw new InvalidOperationException()
        },
        channel => channel switch
        {
            0 => Report("EC3100200078"),
            1 => Report("EC3101210078"),
            2 => Report("EC3102220078"),
            _ => throw new InvalidOperationException()
        });

    private static byte[] Report(string prefix)
    {
        byte[] reply = new byte[65];

        Convert.FromHexString(prefix).CopyTo(reply, 0);

        return reply;
    }

    [Fact]
    public void FixedChannelsAndLedSlotsStayOutOfArgbCommands()
    {
        var config = Report("EC3000001E9F02010000783C000100003C3C");
        config[31] = 7;
        var layout = AuraLayout.Detect(0x19AF,
            command => command == 0x82 ? Report("EC0241554C41332D415233322D3033303400") : config,
            channel => channel switch
            {
                0 => Report("EC3100100007"),
                1 => Report("EC3101200078"),
                2 => Report("EC310221003C"),
                _ => throw new InvalidOperationException()
            });

        var profile = new Profile(true, 1, 0, 0, 0xA1, 0xB2, 0xC3);
        var reports = AuraProtocol.Encode(new LightingSetup(profile), layout).ToArray();

        Assert.False(layout.HasEffect(0));
        Assert.Equal(4, reports.Length);
        Assert.Equal(1, reports[0][2]);
        Assert.Equal(2, reports[1][2]);
        Assert.Equal(Convert.FromHexString("EC36018000"), reports[2][..5]);
        Assert.Equal(new byte[21], reports[2][5..26]);
        Assert.Equal(Convert.FromHexString("A1B2C3A1B2C3"), reports[2][26..32]);

        var frames = AuraProtocol.CreateFrames(layout);

        Assert.Equal(9, frames.Length);
        Assert.Equal(Convert.FromHexString("EC40806414"), frames[5][..5]);
        Assert.Equal(Convert.FromHexString("EC40812814"), frames[8][..5]);
    }

    [Fact]
    public void ReorderedEffectChannelsStillFollowTheDirectHeaderNumbers()
    {
        var layout = AuraLayout.Detect(0x19AF,
            command => command == 0x82 ? Report("EC0241554C41332D415233322D3032303700")
                : Report("EC3000001E9F02010000783C000100003C3C"),
            channel => channel == 0 ? Report("EC310021003C") : Report("EC3101200078"));

        var setup = new LightingSetup(new Profile(true, 2, 1, 0, 0x12, 0x34, 0x56)).SelectIndividual(2)
            .Edit(1, new Profile(false, 1, 0, 0, 0, 0, 0));

        var reports = AuraProtocol.Encode(setup, layout).ToArray();

        Assert.Equal(Convert.FromHexString("EC35010000020001"), reports[0][..8]);
        Assert.Equal(Convert.FromHexString("EC35000000FF"), reports[1][..6]);
        Assert.Equal(Convert.FromHexString("EC36000100123456"), reports[2][..8]);
        Assert.Equal(Convert.FromHexString("EC40812814"), reports[^2][..5]);
    }

    [Fact]
    public void OneHeaderStopsAtTheReportedLimitEvenInTheLastPartialPacket()
    {
        var layout = AuraLayout.Detect(0x1AA6,
            command => command == 0x82 ? Report("EC0241554C41332D415233362D3031303400") : Report("EC3000001E9F0101000018"),
            _ => Report("EC3100200018"));

        var packets = AuraProtocol.CreateFrames(layout);

        AuraProtocol.FillFrames(packets, [0x010203]);

        Assert.Equal(2, packets.Length);
        Assert.Equal(Convert.FromHexString("EC40801404"), packets[1][..5]);
        Assert.Equal(Convert.FromHexString("010203010203010203010203"), packets[1][5..17]);
        Assert.Equal(new byte[48], packets[1][17..]);
    }

    [Theory]
    [InlineData("EC3101200078")] // Duplicate direct index.
    [InlineData("EC3101220078")] // Output missing from the table.
    [InlineData("EC3101100078")] // Fixed channel in place of an ARGB channel.
    [InlineData("EC310121003C")] // Capacity differs from the configuration.
    public void ConflictingDescriptorsCannotProduceAnOutputLayout(string second)
    {
        Assert.Throws<NotSupportedException>(() => AuraLayout.Detect(0x19AF,
            command => command == 0x82 ? Report("EC0241554C41332D415233322D3032303700")
                : Report("EC3000001E9F02010000783C00010000783C"),
            channel => channel == 0 ? Report("EC3100200078") : Report(second)));
    }

    [Fact]
    public void UnknownDevicesAndFirmwareStopBeforeChannelSelection()
    {
        Assert.Throws<NotSupportedException>(() => AuraLayout.Detect(0xFFFF, _ => throw new InvalidOperationException(), _ => throw new InvalidOperationException()));

        Assert.Throws<NotSupportedException>(() => AuraLayout.Detect(0x19AF, _ => Report("EC0241554C41332D415239392D3033303900"), _ => throw new InvalidOperationException()));
    }

    [Fact]
    public void EffectUsesSynchronizedColorsAndCommitsAfterAllChannels()
    {
        var profile = new Profile(true, 2, 255, 0, 0xC0, 0x12, 0x68);
        var reports = AuraProtocol.Encode(new LightingSetup(profile), B860).ToArray();

        Assert.Equal(5, reports.Length);
        Assert.All(reports, report => Assert.Equal(65, report.Length));
        Assert.Equal(Convert.FromHexString("EC350000000200FF00"), reports[0][..9]);
        Assert.Equal(Convert.FromHexString("EC350100000200FF00"), reports[1][..9]);
        Assert.Equal(Convert.FromHexString("EC350200000200FF00"), reports[2][..9]);
        Assert.Equal(Convert.FromHexString("EC36000700C01268C01268C01268"), reports[3][..14]);
        Assert.Equal(Convert.FromHexString("EC3F55"), reports[4][..3]);
    }

    [Fact]
    public void OffClearsAllPixelsAndLatchesOnlyTheFinalBlockOfEachHeader()
    {
        var profile = new Profile(false, 13, 255, 0, 240, 120, 30);
        var reports = AuraProtocol.Encode(new LightingSetup(profile), B860).ToArray();

        Assert.Equal(22, reports.Length);

        for (int header = 0; header < 3; header++)
        {
            Assert.Equal(new byte[] { 0xEC, 0x35, (byte)header, 0, 0, 255, 0, 0, 0 }, reports[header][..9]);

            var blocks = reports.Skip(3 + header * 6).Take(6).ToList();

            Assert.Equal(new byte[] { 0, 20, 40, 60, 80, 100 }, blocks.Select(block => block[3]));
            Assert
                .All(blocks, block =>
            {
                Assert.Equal(65, block.Length);
                Assert.Equal(0xEC, block[0]);
                Assert.Equal(0x40, block[1]);
                Assert.Equal(header, block[2] & 0x7F);
                Assert.Equal(20, block[4]);
                Assert.Equal(new byte[60], block[5..]);
            });

            Assert.Single(blocks, block => (block[2] & 0x80) != 0);
            Assert.Equal(header | 0x80, blocks.Last()[2]);
        }

        Assert.Equal(Convert.FromHexString("EC3F55"), reports.Last()[..3]);
    }
}
