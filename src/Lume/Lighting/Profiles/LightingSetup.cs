using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lume.Lighting.Profiles;

public sealed record LightingSetup(Profile Shared)
{
    public bool Individual { get; init; }

    public Profile[] Channels { get; init; } = [];

    [JsonIgnore]
    public bool Streaming => this.Individual ? this.Channels.Any(channel => channel.Streaming) : this.Shared.Streaming;

    public Profile ForHeader(int index) => this.Individual ? this.Channels[index] : this.Shared;

    public LightingSetup SelectIndividual(int count)
    {
        if (count is < 1 or > 3)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        if (this.Channels.Length == count)
        {
            return this with { Individual = true };
        }

        var channels = Enumerable.Repeat(this.Shared, count).ToArray();

        Array.Copy(this.Channels, channels, Math.Min(count, this.Channels.Length));

        return this with { Individual = true, Channels = channels };
    }

    public LightingSetup Edit(int channel, Profile settings)
    {
        if (!this.Individual)
        {
            return this with { Shared = settings };
        }

        var channels = this.Channels.ToArray();
        channels[channel] = settings;

        return this with { Channels = channels };
    }

    public void CheckCount(int count)
    {
        if (this.Individual && count != this.Channels.Length)
        {
            throw LightingError.Unsupported("HeaderCountChanged");
        }
    }

    public static LightingSetup Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException(Localization.Localizer.T("InvalidProfile"));
        }
        // Through version 1.1, the file contained only the synced configuration.
        if (!root.TryGetProperty(nameof(Shared), out _))
        {
            return new LightingSetup(Profile.Parse(json));
        }

        var setup = root.Deserialize<LightingSetup>();

        if (setup?.Shared?.IsValid() != true ||
            setup.Channels is not { Length: <= 3 } ||
            (setup.Individual && setup.Channels.Length == 0) ||
            setup.Channels.Any(channel => channel?.IsValid() != true))
        {
            throw new InvalidDataException(Localization.Localizer.T("InvalidHeaders"));
        }

        return setup;
    }
}
