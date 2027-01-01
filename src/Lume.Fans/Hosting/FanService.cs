using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using Lume.Fans.Ventilation;
using Lume.Shared;
using Microsoft.Win32.SafeHandles;

namespace Lume.Fans.Hosting;

internal sealed partial class FanService : ServiceBase
{
    internal const string Name = "LumeFans";
    private readonly CancellationTokenSource shutdown = new();
    private readonly HashSet<CancellationTokenSource> connections = [];
    private readonly object gate = new();
    private bool sleeping;
    private Task? listener;

    public FanService()
    {
        this.ServiceName = Name;
        this.CanShutdown = true;
        this.CanHandlePowerEvent = true;
    }

    protected override void OnStart(string[] args)
    {
        var pipe = CreatePipe(FanProtocol.PipeName);
        this.listener = Task.Run(async () =>
        {
            try
            {
                using (pipe)
                {
                    await this.Listen(pipe, this.shutdown.Token, temperatures: false);
                }
            }
            catch (OperationCanceledException) when (this.shutdown.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                Program.Log(error);
                Environment.Exit(1);
            }
        });

        this.listener = Task.WhenAll(this.listener, Task.Run(this.MonitorTemperatures));
    }

    private async Task MonitorTemperatures()
    {
        try
        {
            using var pipe = CreatePipe(TemperatureProtocol.PipeName);

            await this.Listen(pipe, this.shutdown.Token, temperatures: true);
        }
        catch (OperationCanceledException) when (this.shutdown.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            // A monitoring error must never bring down the PWM supervisor.
            Program.Log(error);
        }
    }

    protected override void OnStop()
    {
        this.shutdown.Cancel();

        this.listener?.GetAwaiter().GetResult();
    }

    protected override void OnShutdown() => this.OnStop();

    protected override bool OnPowerEvent(PowerBroadcastStatus powerStatus)
    {
        lock (this.gate)
        {
            if (powerStatus == PowerBroadcastStatus.Suspend)
            {
                this.sleeping = true;

                foreach (var session in this.connections.ToArray())
                {
                    session.Cancel();
                }
            }
            else if (powerStatus is PowerBroadcastStatus.ResumeAutomatic or PowerBroadcastStatus.ResumeSuspend
                or PowerBroadcastStatus.ResumeCritical)
            {
                this.sleeping = false;
            }
        }

        return true;
    }

    private static NamedPipeServerStream CreatePipe(string name)
    {
        var security = new PipeSecurity();

        security.SetAccessRuleProtection(true, false);
        security.SetOwner(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));

        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));

        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid,
            null),
            PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize,
            AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 128, 4096, security);
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);

    private static bool Authorized(NamedPipeServerStream pipe)
    {
        if (GetNamedPipeClientProcessId(pipe.SafePipeHandle, out uint id) == 0)
        {
            return false;
        }

        using var client = Process.GetProcessById(checked((int)id));
        string expected = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Lume.exe"));

        return client.SessionId > 0 && string.Equals(client.MainModule?.FileName, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static Process Launch(string argument)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            WorkingDirectory = AppContext.BaseDirectory,
            ArgumentList = { argument }
        };

        return Process.Start(start) ?? throw new IOException("Could not start the fan control process.");
    }

    private static async Task Finish(Process worker, int seconds)
    {
        worker.StandardInput.BaseStream.Dispose();

        try
        {
            await worker.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(seconds));
        }
        catch (System.TimeoutException)
        {
            worker.Kill();
            await worker.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2));
            Program.Log(new System.TimeoutException("The fan control process is unresponsive."));
        }
    }

    private static async Task Recover()
    {
        if (new FanDevice().Pending == 0)
        {
            return;
        }

        using var worker = Launch("--recover");

        await Finish(worker, 12);

        if (worker.ExitCode != 0)
        {
            Program.Log(new IOException("Could not confirm automatic fan control. Check the cooling system and restart your PC."));
        }
    }

    private async Task Listen(NamedPipeServerStream pipe, CancellationToken stop, bool temperatures)
    {
        if (!temperatures)
        {
            await Recover();
        }

        while (!stop.IsCancellationRequested)
        {
            await pipe.WaitForConnectionAsync(stop);

            try
            {
                if (Authorized(pipe))
                {
                    using var session = CancellationTokenSource.CreateLinkedTokenSource(stop);

                    lock (this.gate)
                    {
                        if (this.sleeping)
                        {
                            continue;
                        }

                        this.connections.Add(session);
                    }

                    try
                    {
                        if (temperatures)
                        {
                            await ServeTemperatures(pipe, session.Token);
                        }
                        else
                        {
                            await Serve(pipe, session.Token);
                        }
                    }
                    finally
                    {
                        lock (this.gate)
                        {
                            this.connections.Remove(session);
                        }
                    }
                }
            }
            catch (Exception error) when (error is IOException or InvalidDataException or OperationCanceledException or ArgumentException
                or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or System.TimeoutException)
            {
                if (error is System.TimeoutException or System.ComponentModel.Win32Exception)
                {
                    Program.Log(error);
                }
            }
            finally
            {
                pipe.Disconnect();
            }
        }
    }

    private static async Task ServeTemperatures(NamedPipeServerStream pipe, CancellationToken stop)
    {
        Process? reader = null;
        var request = new byte[1];

        try
        {
            while (true)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);

                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                await pipe.ReadExactlyAsync(request, timeout.Token);

                if (request[0] != TemperatureProtocol.Poll)
                {
                    return;
                }

                timeout.CancelAfter(TimeSpan.FromSeconds(reader == null ? 20 : 6));

                reader ??= Launch("--temperatures");
                await reader.StandardInput.BaseStream.WriteAsync(request, timeout.Token);

                var frame = await TemperatureProtocol.ReadAsync(reader.StandardOutput.BaseStream, CancellationToken.None)
                    .WaitAsync(timeout.Token);

                await pipe.WriteAsync(frame, timeout.Token);
            }
        }
        finally
        {
            if (reader != null)
            {
                using (reader)
                {
                    await Finish(reader, 3);
                }
            }
        }
    }

    private static async Task SendFinal(NamedPipeServerStream pipe, FanState status, CancellationToken token)
    {
        await pipe.WriteAsync(FanProtocol.Response(new FanStatus(status)), token);
        // Disconnect discards queued responses. Wait for the client to close the connection.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);

        timeout.CancelAfter(TimeSpan.FromSeconds(1));

        int received = await pipe.ReadAsync(new byte[1], timeout.Token);

        if (received != 0)
        {
            throw new InvalidDataException("The session has already ended.");
        }
    }

    private static async Task Serve(NamedPipeServerStream pipe, CancellationToken stop)
    {
        Process? worker = null;
        var request = new byte[FanProtocol.RequestSize];
        var response = new byte[FanProtocol.ResponseSize];

        try
        {
            while (true)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);

                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                await pipe.ReadExactlyAsync(request, timeout.Token);
                FanProtocol.ParseRequest(request);

                if (worker == null)
                {
                    var device = new FanDevice();
                    var status = device.Pending != 0 ? FanState.Recovery : device.Availability;

                    if (status != FanState.Ready)
                    {
                        await SendFinal(pipe, status, timeout.Token);

                        return;
                    }

                    worker = Launch("--pwm");
                    timeout.CancelAfter(TimeSpan.FromSeconds(10));
                }
                else
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(4));
                }

                try
                {
                    await worker.StandardInput.BaseStream.WriteAsync(request, timeout.Token);
                    await worker.StandardOutput.BaseStream.ReadExactlyAsync(response).AsTask().WaitAsync(timeout.Token);
                }
                catch (IOException)
                {
                    var status = new FanDevice().Pending == 0 ? FanState.SensorFault : FanState.Recovery;

                    await SendFinal(pipe, status, timeout.Token);

                    return;
                }

                var result = FanProtocol.ParseResponse(response);

                if (!result.HasReadings)
                {
                    await SendFinal(pipe, result.State, timeout.Token);

                    return;
                }

                await pipe.WriteAsync(response, timeout.Token);
            }
        }
        finally
        {
            if (worker != null)
            {
                using (worker)
                {
                    await Finish(worker, 6);
                }

                await Recover();
            }
        }
    }
}
