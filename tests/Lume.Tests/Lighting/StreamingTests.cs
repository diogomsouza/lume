using System.IO;
using System.Text.Json;
using Lume.Lighting.Animation;
using Lume.Lighting.Aura;
using Lume.Lighting.Profiles;
using Xunit;

namespace Lume.Tests.Lighting;

public sealed class StreamingTests
{
    [Fact]
    public void LegacyProfileUsesTheDefaultPaletteAndDisabledPaletteDoesNotStartWorker()
    {
        var original = Profile.Parse("""{"Enabled":true,"Mode":13,"Speed":1,"Direction":0,"R":0,"G":255,"B":19}""");

        Assert.True(original.Streaming);

        var selected = original.WithPalette(new Palette([0x884400, 0x334455, 0x112233]));
        var saved = Profile.Parse(JsonSerializer.Serialize(selected with { Enabled = false }));

        Assert.False(saved.Streaming);
        Assert.True((saved with { Enabled = true }).Streaming);
        Assert.Equal(new[] { 0x884400, 0x334455, 0x112233 }, saved.Stars.Colors);
        Assert.True((selected with { Mode = 5 }).Streaming);
        Assert.Equal(255, AuraProtocol.Encode(new LightingSetup(original), AuraProtocolTests.B860).First()[5]);
    }

    [Fact]
    public void InvalidPaletteIsRejectedBeforeTheControllerIsUsed()
    {
        var invalid = new Profile(true, 13, 1, 0, 0, 0, 0) { Stars = new Palette([]) };

        Assert.Throws<InvalidDataException>(() => Profile.Parse(JsonSerializer.Serialize(invalid)));

        var incomplete = new Palette([0x002244, 0x112233, 0x445566]) { Paired = true };

        Assert.Throws<InvalidDataException>(() => Profile.Parse(JsonSerializer.Serialize(invalid with { Stars = incomplete })));
    }

    [Fact]
    public void TimingSurvivesProfileReloadAndZeroFadeSwitchesAtTheBoundary()
    {
        var legacy = Profile.Parse("""{"Enabled":true,"Mode":13,"Stars":{"Custom":true,"Colors":[2097152,16711680,32,255],"Paired":true}}""");

        Assert.Equal(20, legacy.StarHoldSeconds);
        Assert.Equal(2, legacy.StarFadeSeconds);

        var custom = legacy with { StarHoldSeconds = 7, StarFadeSeconds = 4 };
        var effect = new LightAnimation(Profile.Parse(JsonSerializer.Serialize(custom)));
        var pixels = new int[8];

        effect.Render(8, pixels);
        Assert.InRange(pixels.Count(rgb => rgb == 0x180008), 5, 8);

        var instant = custom with { StarFadeSeconds = 0 };
        effect = new LightAnimation(Profile.Parse(JsonSerializer.Serialize(instant)));
        effect.Render(6.99, pixels);
        Assert.InRange(pixels.Count(rgb => rgb == 0x200000), 5, 8);
        effect.Render(7, pixels);
        Assert.InRange(pixels.Count(rgb => rgb == 0x000020), 5, 8);
        effect.Render(14, pixels);
        Assert.InRange(pixels.Count(rgb => rgb == 0x200000), 5, 8);

        var noPeriod = instant with { StarHoldSeconds = 0 };

        Assert.Throws<InvalidDataException>(() => Profile.Parse(JsonSerializer.Serialize(noPeriod)));
    }

    [Fact]
    public void LegacySharedBackgroundSurvivesPairReorderAndSave()
    {
        var profile = Profile.Parse("""{"Enabled":true,"Mode":13,"Speed":1,"Stars":{"Custom":true,"Colors":[10,20,30,40]}}""");
        var reordered = profile.WithPalette(profile.ActivePalette!.Move(2, 0));
        var restored = Profile.Parse(JsonSerializer.Serialize(reordered));

        Assert.Equal(new[] { 10, 40, 10, 20, 10, 30 }, restored.ActivePalette!.Colors);
        Assert.Equal(new[] { 10, 20, 30, 40 }, profile.Stars.Colors);
    }

    [Fact]
    public void PairsKeepTheirOrderAndBlendBothColorsWithoutRestartingTheFlashes()
    {
        var pairs = new Palette([0x200000, 0xFF0000, 0x002000, 0x00FF00, 0x000020, 0x0000FF]) { Paired = true };
        var profile = new Profile(true, 13, 1, 0, 0, 0, 0) { Stars = pairs.Move(0, 2) };
        var effect = new LightAnimation(Profile.Parse(JsonSerializer.Serialize(profile)));
        var pixels = new int[8];

        void CheckBurst(double seconds, int background, int flash)
        {
            effect.Render(seconds, pixels);
            Assert.Single(pixels, rgb => rgb == flash);
            Assert.Equal(5, pixels.Count(rgb => rgb == background));
        }

        CheckBurst(0.54, 0x002000, 0x00FF00);
        CheckBurst(19.27, 0x002000, 0x00FF00);
        CheckBurst(20.50, 0x001808, 0x00BF40);
        CheckBurst(22.97, 0x000020, 0x0000FF);
        CheckBurst(44.90, 0x200000, 0xFF0000);
        CheckBurst(67.34, 0x002000, 0x00FF00);
    }

    [Theory]
    [InlineData(255)]
    [InlineData(0)]
    [InlineData(1)]
    public void PairDurationUsesRealSecondsAtEveryFlashSpeed(byte speed)
    {
        var pairs = new Palette([0x200000, 0xFF0000, 0x000020, 0x0000FF]) { Paired = true };
        var effect = new LightAnimation(new Profile(true, 13, speed, 0, 0, 0, 0) { Stars = pairs });
        var pixels = new int[8];

        void CheckBackground(double seconds, int expected)
        {
            effect.Render(seconds, pixels);
            // The flash and its two neighbors can be lit during the transition.
            Assert.InRange(pixels.Count(rgb => rgb == expected), 5, 8);
        }

        CheckBackground(20, 0x200000);
        CheckBackground(21, 0x100010);
        CheckBackground(22, 0x000020);
        CheckBackground(42, 0x000020);
        CheckBackground(43, 0x100010);
        CheckBackground(44, 0x200000);
    }

    [Fact]
    public void DirectFramesRepeatAcrossPacketBoundariesAndLatchEachOutput()
    {
        var packets = AuraProtocol.CreateFrames(AuraProtocolTests.B860);

        AuraProtocol.FillFrames(packets, [0xAA0011, 0xBA1021, 0xCA2031, 0xDA3041, 0xEA4051, 0xFA5061, 0x006071, 0x107081]);
        Assert.Equal(18, packets.Length);
        Assert.Equal(Convert.FromHexString("EC40000014AA0011BA1021"), packets[0][..11]);
        Assert.Equal(Convert.FromHexString("EC40001414EA4051FA5061"), packets[1][..11]);
        Assert.Equal(Convert.FromHexString("EC40826414EA4051FA5061"), packets[17][..11]);
        Assert.Equal(packets[0][5..], packets[6][5..]);
        Assert.Equal(packets[0][5..], packets[12][5..]);
        Assert.Equal(Convert.FromHexString("107081"), packets[17][^3..]);
    }

    [Fact]
    public void SingleToneBoostsIntensityWithoutAddingBlueToAmber()
    {
        var profile = new Profile(true, 13, 1, 0, 0, 0, 0) { Stars = new Palette([0xFF3200]) };
        var effect = new LightAnimation(Profile.Parse(JsonSerializer.Serialize(profile)));
        var pixels = new int[8];

        effect.Render(0.54, pixels);

        Assert.Equal(0xFF3200, pixels.Max());
        Assert.InRange(pixels.Min() >> 16, 1, 127);
        Assert
            .All(pixels, rgb =>
        {
            Assert.Equal(0, rgb & 255);
            Assert.InRange(Math.Abs(((rgb >> 8) & 255) - (rgb >> 16) * 50.0 / 255), 0, 1);
        });
    }

    [Fact]
    public void StarburstsKeepBackgroundBetweenBriefSynchronizedFlashes()
    {
        var profile = new Profile(true, 13, 1, 0, 0, 0, 0) { Stars = new Palette([0x200000, 0xFFFFFF, 0x2288CC]) };
        var effect = new LightAnimation(profile);
        var pixels = new int[8];

        effect.Render(0.52, pixels);
        Assert.All(pixels, rgb => Assert.Equal(0x200000, rgb));
        effect.Render(0.54, pixels);
        Assert.Single(pixels, rgb => rgb == 0xFFFFFF);
        Assert.Equal(5, pixels.Count(rgb => rgb == 0x200000));
        effect.Render(0.61, pixels);
        Assert.All(pixels, rgb => Assert.Equal(0x200000, rgb));
        effect.Render(1.78, pixels);
        Assert.Single(pixels, rgb => rgb == 0xFFFFFF);
        effect.Render(22.97, pixels);
        Assert.Single(pixels, rgb => rgb == 0x2288CC);
    }
}
