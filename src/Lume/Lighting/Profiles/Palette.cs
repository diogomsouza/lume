using System.Text.Json.Serialization;
using Lume.Lighting.Animation;

namespace Lume.Lighting.Profiles;

public sealed record Palette(int[] Colors)
{
    public const int Limit = 6;
    public const int PairLimit = 5;

    // Each Storm entry stores [background, flash] in that order.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Paired { get; init; }

    [JsonIgnore]
    public int EntrySize => this.Paired ? 2 : 1;

    [JsonIgnore]
    public int Count => this.Colors.Length / this.EntrySize;

    [JsonIgnore]
    public bool CanAdd => this.Count < (this.Paired ? PairLimit : Limit);

    public Palette AsPairs()
    {
        if (this.Paired)
        {
            return this;
        }

        // Older profiles used a single color or a shared background for all flashes.
        int first = this.Colors[0];
        int[] pairs = this.Colors.Length == 1
            ? [LightAnimation.Mix(0, first, 0.28), first]
            : this.Colors.Skip(1).SelectMany(flash => new[] { first, flash }).ToArray();

        return this with { Paired = true, Colors = pairs };
    }

    public Palette Move(int source, int target)
    {
        var colors = this.Colors.ToList();
        var entry = colors.GetRange(source * this.EntrySize, this.EntrySize);

        colors.RemoveRange(source * this.EntrySize, this.EntrySize);
        colors.InsertRange(target * this.EntrySize, entry);

        return this with { Colors = colors.ToArray() };
    }

    public bool IsValidFor(byte mode) => this.Colors is not null
        && (this.Paired
            ? mode == 13 && this.Colors.Length is >= 2 and <= PairLimit * 2 && this.Colors.Length % 2 == 0
            : this.Colors.Length is >= 1 and <= Limit)
        && this.Colors.All(color => color is >= 0 and <= 0xFFFFFF);
}
