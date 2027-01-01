using System.IO;
using System.Text.Json;
using Lume.Lighting.Profiles;

namespace Lume.Storage;

internal static class LightingStore
{
    private static readonly string file = Path.Combine(AppPaths.DataFolder, "perfil.json");

    internal static bool HasProfile => File.Exists(file);

    internal static LightingSetup Load() => LightingSetup.Parse(File.ReadAllText(file));

    internal static void Save(LightingSetup setup)
    {
        Directory.CreateDirectory(AppPaths.DataFolder);

        string temp = file + ".tmp";

        File.WriteAllText(temp, JsonSerializer.Serialize(setup));
        File.Move(temp, file, true);
    }
}
