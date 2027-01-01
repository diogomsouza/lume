using System.Diagnostics;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;

namespace Lume.Fans.Hosting;

internal static class ServiceSetup
{
    private const string Key = @"SYSTEM\CurrentControlSet\Services\" + FanService.Name;
    private static readonly TimeSpan deadline = TimeSpan.FromSeconds(25);

    // Only the elevated installer in the protected directory can register the service.
    internal static void Run(string action)
    {
        using var identity = WindowsIdentity.GetCurrent();
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Lume");
        string expected = Path.Combine(folder, "Ventilacao", "Lume.Fans.exe");

        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator) ||
            !string.Equals(Environment.ProcessPath, expected, StringComparison.OrdinalIgnoreCase) ||
            File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint) ||
            File.GetAttributes(Path.GetDirectoryName(expected)!).HasFlag(FileAttributes.ReparsePoint))
        {
            throw new UnauthorizedAccessException("Invalid installation path or insufficient permissions.");
        }

        string image = $"\"{expected}\"";
        bool exists;

        using (var key = Registry.LocalMachine.OpenSubKey(Key))
        {
            exists = key != null;

            if (exists && (!string.Equals(key!.GetValue("ImagePath") as string, image, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(key.GetValue("ObjectName") as string, "LocalSystem", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("This service belongs to another installation.");
            }
        }

        if (exists)
        {
            using var service = new ServiceController(FanService.Name);

            if (service.Status != ServiceControllerStatus.Stopped)
            {
                if (service.Status != ServiceControllerStatus.StopPending)
                {
                    service.Stop(stopDependentServices: false);
                }

                service.WaitForStatus(ServiceControllerStatus.Stopped, deadline);
            }
        }

        if (action == "--uninstall" && exists)
        {
            Sc("delete");
        }

        if (action != "--install")
        {
            return;
        }

        try
        {
            Sc(exists ? "config" : "create", "binPath=", image, "start=", "auto", "DisplayName=", "Lume - Fan Control");

            Sc("description", "Manages fan profiles and returns control to the BIOS when Lume exits.");
            Sc("failure", "reset=", "86400", "actions=", "restart/5000/restart/10000/restart/30000");

            using var service = new ServiceController(FanService.Name);

            service.Start();
            service.WaitForStatus(ServiceControllerStatus.Running, deadline);
        }
        catch
        {
            if (!exists && string.Equals(Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + Key, "ImagePath", null) as string, image, StringComparison.OrdinalIgnoreCase))
            {
                Sc("delete");
            }

            throw;
        }
    }

    private static void Sc(string command, params string[] args)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            ArgumentList = { command, FanService.Name }
        };

        foreach (var argument in args)
        {
            start.ArgumentList.Add(argument);
        }

        using var sc = Process.Start(start) ?? throw new IOException("Could not start the service manager.");

        if (!sc.WaitForExit(15000) || sc.ExitCode != 0)
        {
            throw new IOException($"Failed to run sc.exe {command}.");
        }
    }
}
