using System.IO;
using System.Text.Json;
using Lume.Lighting.Aura;
using Lume.Lighting.Profiles;
using Xunit;

namespace Lume.Tests.Lighting;

public sealed class LightingSetupTests
{
    private static readonly Profile red = new(true, 1, 0, 0, 255, 0, 0);

    [Fact]
    public void LegacyProfileAndIndividualSettingsSurviveSwitchingAndReloading()
    {
        var legacy = LightingSetup.Parse("""{"Enabled":true,"Mode":1,"R":88,"G":15,"B":172}""");

        Assert.False(legacy.Individual);

        var initial = legacy.SelectIndividual(3);
        var stars = red with
        {
            Mode = 13,
            Stars = new Palette([0, 0xFF5500, 0x102030, 0x336699]) { Paired = true },
            StarHoldSeconds = 9,
            StarFadeSeconds = 3
        };

        var separate = initial.Edit(1, stars);

        Assert.True(separate.Streaming);
        Assert.Equal(legacy.Shared, initial.ForHeader(1));

        var shared = (separate with { Individual = false }).Edit(0, red);

        Assert.False(shared.Streaming);

        var restored = LightingSetup.Parse(JsonSerializer.Serialize(shared));

        Assert.Equal(255, restored.ForHeader(1).R);

        var again = restored.SelectIndividual(3);

        Assert.Equal(88, again.ForHeader(0).R);
        Assert.Equal(172, again.ForHeader(2).B);
        Assert.Equal(stars.Stars.Colors, again.ForHeader(1).Stars.Colors);
        Assert.Equal(9, again.ForHeader(1).StarHoldSeconds);
        Assert.Equal(3, again.ForHeader(1).StarFadeSeconds);
        Assert.True(again.Streaming);
    }

    [Fact]
    public void InvalidOrMissingChannelsCannotBeApplied()
    {
        var setup = new LightingSetup(red).SelectIndividual(2);

        Assert.Throws<NotSupportedException>(() => AuraProtocol.Encode(setup, AuraProtocolTests.B860).First());

        var invalid = setup.Edit(0, red with { Mode = 99 });

        Assert.Throws<InvalidDataException>(() => LightingSetup.Parse(JsonSerializer.Serialize(invalid)));
        Assert.Throws<InvalidDataException>(() => LightingSetup.Parse(JsonSerializer.Serialize(setup with { Channels = [] })));
    }

    [Fact]
    public void NativeEffectsUseTheirOwnSpeedAndColorSlotsBeforeASingleCommit()
    {
        var setup = new LightingSetup(red).SelectIndividual(3)
            .Edit(1, new Profile(true, 2, 255, 0, 0, 255, 0))
            .Edit(2, new Profile(true, 3, 1, 0, 0, 0, 255));

        var reports = AuraProtocol.Encode(setup, AuraProtocolTests.B860).ToArray();

        Assert.Equal(5, reports.Length);
        Assert.Equal(Convert.FromHexString("EC3500000001000000"), reports[0][..9]);
        Assert.Equal(Convert.FromHexString("EC350100000200FF00"), reports[1][..9]);
        Assert.Equal(Convert.FromHexString("EC3502000003000100"), reports[2][..9]);
        Assert.Equal(Convert.FromHexString("EC36000700FF000000FF000000FF"), reports[3][..14]);
        Assert.Equal(Convert.FromHexString("EC3F55"), reports[4][..3]);
    }

    [Fact]
    public void MixedSetupKeepsNativeAndDisabledHeadersOutOfTheAnimationLoop()
    {
        var cycle = red with { Mode = 4, Speed = 1, Cycle = new Palette([0x405060, 0xAABBCC]) };
        var setup = new LightingSetup(red).SelectIndividual(3)
            .Edit(0, cycle with { Enabled = false })
            .Edit(2, cycle);

        var layout = AuraProtocolTests.B860;
        var reports = AuraProtocol.Encode(setup, layout).ToArray();

        Assert.Equal(new byte[] { 255, 1, 255 }, reports.Take(3).Select(report => report[5]));
        Assert.Equal(Convert.FromHexString("EC36000200000000FF0000000000"), reports[3][..14]);

        var frames = reports.Where(report => report[1] == 0x40).ToArray();

        Assert.Equal(12, frames.Length);
        Assert
            .All(frames.Take(6), frame =>
        {
            Assert.Equal(0, frame[2] & 0x7F);
            Assert.Equal(new byte[60], frame[5..]);
        });

        Assert
            .All(frames.Skip(6), frame =>
        {
            Assert.Equal(2, frame[2] & 0x7F);
            Assert.Equal(Convert.FromHexString("405060"), frame[5..8]);
        });

        var animation = Assert.Single(AuraProtocol.CreateAnimations(setup, layout));
        var update = animation.Render(2.5);

        Assert.Equal(6, update.Length);
        Assert
            .All(update, frame =>
        {
            Assert.Equal(2, frame[2] & 0x7F);
            Assert.Equal(Convert.FromHexString("AABBCC"), frame[5..8]);
        });

        Assert.Empty(animation.Render(2.5));
    }

    [Fact]
    public void TwoSimultaneousPalettesEmitIndependentFrames()
    {
        var setup = new LightingSetup(red).SelectIndividual(3)
            .Edit(0, red with { Mode = 4, Speed = 1, Cycle = new Palette([0, 0xABCDEF]) })
            .Edit(2, red with { Mode = 5, Speed = 1, Rainbow = new Palette([0xFF0000, 0x00FF00]) });

        var restored = LightingSetup.Parse(JsonSerializer.Serialize(setup));
        var streams = AuraProtocol.CreateAnimations(restored, AuraProtocolTests.B860);

        Assert.Equal(2, streams.Length);

        var cycle = streams[0].Render(0);
        var rainbow = streams[1].Render(0);

        Assert.Equal(Convert.FromHexString("EC40000014000000"), cycle[0][..8]);
        Assert.Equal(Convert.FromHexString("EC40020014FF0000"), rainbow[0][..8]);
        Assert.Equal(Convert.FromHexString("00FF00"), rainbow[0][17..20]);
        Assert.Equal(Convert.FromHexString("ABCDEF"), streams[0].Render(2.5)[0][5..8]);
        Assert.Equal(Convert.FromHexString("00FF00"), streams[1].Render(2.25)[0][5..8]);
    }
}
