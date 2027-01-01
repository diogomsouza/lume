using System;
using System.IO;

namespace Lume.Storage;

internal static class AppPaths
{
    internal static readonly string DataFolder = FindDataFolder();

    private static string FindDataFolder()
    {
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, "Lume.portable")))
        {
            return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "data"));
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lume");
    }
}
