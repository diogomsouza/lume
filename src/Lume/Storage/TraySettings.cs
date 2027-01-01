using System;
using System.IO;
using System.Text.Json;

namespace Lume.Storage;

internal sealed record TraySettings(bool ShowCpuTemperature = false, string? Language = null)
{
    private static readonly string file = Path.Combine(AppPaths.DataFolder, "bandeja.json");

    internal static TraySettings Load()
    {
        try
        {
            if (File.Exists(file))
            {
                return JsonSerializer.Deserialize<TraySettings>(File.ReadAllText(file)) ?? new TraySettings();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Program.Log(error.Message);
        }

        return new TraySettings();
    }

    internal void Save()
    {
        Directory.CreateDirectory(AppPaths.DataFolder);

        string temp = file + ".tmp";

        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, file, true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }
}
