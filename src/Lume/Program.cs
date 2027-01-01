using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Lume.Lighting;
using Lume.Lighting.Profiles;
using Lume.Storage;
using Lume.Tray;

namespace Lume;

internal static partial class Program
{
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SetCurrentProcessExplicitAppUserModelID(string appId);

    [STAThread]
    public static int Main(string[] args)
    {
        SetCurrentProcessExplicitAppUserModelID("Lume.Desktop.ARGB");

        bool interactive = args.Length == 0;

        try
        {
            // Startup is registered system-wide. Only restore lighting for accounts with a saved profile.
            if (args is ["--login"] && !LightingStore.HasProfile)
            {
                return 0;
            }

            Directory.CreateDirectory(AppPaths.DataFolder);

            if (args is ["--detect"])
            {
                string report = Path.Combine(AppPaths.DataFolder, "controlador.txt");
                string board = (Playback.Board.Model.Length == 0 ? "Unknown motherboard" : Playback.Board.Model) + Environment.NewLine;

                try
                {
                    File.WriteAllText(report, board + Playback.Inspect().Description);

                    return 0;
                }
                catch (Exception error)
                {
                    File.WriteAllText(report, board + error.Message);

                    return 1;
                }
            }

            if (interactive || args is ["--login"])
            {
                return TrayHost.Run(interactive);
            }

            if (args is ["--restore"])
            {
                Playback.Run(LightingStore.Load(), save: false);

                return 0;
            }

            if (args is ["--play", var signal, var json] && Guid.TryParseExact(signal, "N", out _))
            {
                using var confirmed = EventWaitHandle.OpenExisting(signal);
                var profile = LightingSetup.Parse(json);

                if (!Playback.NeedsStream(profile))
                {
                    return 1;
                }

                Playback.Run(profile, save: true, confirmed);

                return 0;
            }

            if (args is ["--measure", var effect] && byte.TryParse(effect, out byte mode) && mode is 4 or 5 or 13)
            {
                Measurement.Run(mode);

                return 0;
            }

            if (args is ["--stop"])
            {
                Playback.Stop();

                return 0;
            }

            return 1;
        }
        catch (Exception error)
        {
            Log(error.Message);

            if (interactive)
            {
                MessageBox.Show(error.Message, "Lume", MessageBoxButton.OK, MessageBoxImage.Error);
            }

            return 1;
        }
    }

    internal static void Log(string text)
    {
        try
        {
            File.WriteAllText(Path.Combine(AppPaths.DataFolder, "ultima-execucao.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine(error);
        }
    }
}
