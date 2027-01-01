using System.Windows.Media;
using Lume.Lighting.Profiles;

namespace Lume.Controls;

internal static class LightingColors
{
    internal static Color ToColor(this Profile profile) => Color.FromRgb(profile.R, profile.G, profile.B);

    internal static Color FromRgb(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
