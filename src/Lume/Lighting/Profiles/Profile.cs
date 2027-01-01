using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lume.Lighting.Profiles;

public sealed record Profile(bool Enabled, byte Mode, byte Speed, byte Direction, byte R, byte G, byte B)
{
    public Palette Cycle { get; init; } = new([0xFF0000, 0xFF9400, 0xFEFF00, 0x00FF0E, 0x00F8FF, 0x0200FF]);

    public Palette Rainbow { get; init; } = new([0xFF0000, 0xFF9500, 0xEDFF00, 0x00FF04, 0x00BFFF, 0x0006FF]);

    public Palette Stars { get; init; } = new([0x004D0A, 0x00B003, 0x01004D, 0x000AB0]) { Paired = true };

    public const int MaxHoldSeconds = 3600;
    public const int MaxFadeSeconds = 600;

    public int StarHoldSeconds { get; init; } = 20;

    public int StarFadeSeconds { get; init; } = 2;

    [JsonIgnore]
    public Palette? ActivePalette => this.Mode switch
    {
        4 => this.Cycle,
        5 => this.Rainbow,
        13 => this.Stars.AsPairs(),
        _ => null
    };

    [JsonIgnore]
    public bool Streaming => this.Enabled && this.ActivePalette != null;

    public Profile WithPalette(Palette palette)
    {
        if (!palette.IsValidFor(this.Mode))
        {
            throw new ArgumentException("Invalid palette for this effect.", nameof(palette));
        }

        return this.Mode switch
        {
            4 => this with { Cycle = palette },
            5 => this with { Rainbow = palette },
            13 => this with { Stars = palette },
            _ => throw new InvalidOperationException("This effect uses a single color.")
        };
    }

    public static Profile Parse(string json)
    {
        var profile = JsonSerializer.Deserialize<Profile>(json);

        if (profile?.IsValid() != true)
        {
            throw new InvalidDataException(Localization.Localizer.T("InvalidProfile"));
        }

        return profile;
    }

    internal bool IsValid() => this.Mode is 1 or 2 or 3 or 4 or 5 or 13
        && this.Speed is 0 or 1 or 255 && this.Direction is 0 or 1 or 255
        && this.StarHoldSeconds is >= 1 and <= MaxHoldSeconds && this.StarFadeSeconds is >= 0 and <= MaxFadeSeconds
        && this.Cycle?.IsValidFor(4) == true && this.Rainbow?.IsValidFor(5) == true && this.Stars?.IsValidFor(13) == true;
}
