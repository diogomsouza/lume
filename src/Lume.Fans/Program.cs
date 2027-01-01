using System.Diagnostics;
using System.Security.Principal;
using System.ServiceProcess;
using Lume.Fans.Hosting;
using Lume.Fans.Temperatures;
using Lume.Fans.Ventilation;
using Lume.Shared;

namespace Lume.Fans;

internal static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            if (args is ["--install" or "--prepare" or "--uninstall"])
            {
                ServiceSetup.Run(args[0]);

                return 0;
            }

            using var identity = WindowsIdentity.GetCurrent();

            if (!identity.IsSystem || Environment.UserInteractive)
            {
                return 1;
            }

            if (args is ["--pwm" or "--recover"])
            {
                return RunWorker(args[0] == "--recover");
            }

            if (args is ["--temperatures"])
            {
                return RunTemperatures();
            }

            if (args.Length != 0)
            {
                return 1;
            }

            using var host = new FanService();

            ServiceBase.Run(host);

            return 0;
        }
        catch (Exception error)
        {
            Log(error);

            return 1;
        }
    }

    internal static void Log(Exception error)
    {
        try
        {
            EventLog.WriteEntry(FanService.Name, error.ToString(), EventLogEntryType.Error);
        }
        catch (Exception)
        {
            Trace.WriteLine(error);
        }
    }

    private static int RunTemperatures()
    {
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        using var sensors = new TemperatureSensors();

        while (Task.Run(input.ReadByte).WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult() == TemperatureProtocol.Poll)
        {
            output.Write(TemperatureProtocol.Encode(sensors.Read()));
            output.Flush();
        }

        return 0;
    }

    private static int RunWorker(bool recovery)
    {
        // When the service restarts, it must wait for the previous process to release the fans.
        using var mutex = new Mutex(false, @"Global\Lume.Fans.Pwm");

        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(6)))
            {
                throw new System.TimeoutException("A fan control process is already running.");
            }
        }
        catch (AbandonedMutexException)
        {
            // The previous process was forcibly terminated. The mask remains in the registry.
        }

        try
        {
            var device = new FanDevice();

            if (recovery)
            {
                return FanSession.Recover(device) ? 0 : 2;
            }

            var session = new FanSession(device);

            try
            {
                using var input = Console.OpenStandardInput();
                using var output = Console.OpenStandardOutput();
                var buffer = new byte[FanProtocol.RequestSize];

                while (!session.Closed)
                {
                    // EOF signals supervisor termination. The timeout also covers a stalled supervisor.
                    try
                    {
                        Task.Run(() => input.ReadExactly(buffer)).WaitAsync(TimeSpan.FromSeconds(6)).GetAwaiter().GetResult();
                    }
                    catch (EndOfStreamException)
                    {
                        break;
                    }

                    var response = session.Exchange(FanProtocol.ParseRequest(buffer));

                    output.Write(FanProtocol.Response(response));
                    output.Flush();
                }

                return 0;
            }
            finally
            {
                session.Stop();
            }
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }
}
