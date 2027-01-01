using System;
using System.IO;
using System.IO.Pipes;
using Lume.Shared;

namespace Lume.ServiceClient;

internal sealed class FanControl : IDisposable
{
    private NamedPipeClientStream? pipe;

    internal async Task<FanStatus> Exchange(FanPlan? plan)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(this.pipe == null ? 12 : 6));
            var connection = this.pipe;

            if (connection == null)
            {
                // Never reapply a change after losing a session.
                if (plan.HasValue)
                {
                    return new FanStatus(FanState.Offline);
                }

                connection = ServicePipe.Create(FanProtocol.PipeName);
                this.pipe = connection;
                await ServicePipe.Connect(connection, timeout.Token);
            }

            await connection.WriteAsync(FanProtocol.Request(plan), timeout.Token);

            var bytes = new byte[FanProtocol.ResponseSize];

            await connection.ReadExactlyAsync(bytes, timeout.Token);

            var status = FanProtocol.ParseResponse(bytes);

            if (!status.HasReadings)
            {
                this.Dispose();
            }

            return status;
        }
        catch (Exception error) when (error is IOException or TimeoutException or OperationCanceledException
            or InvalidOperationException or UnauthorizedAccessException or InvalidDataException or System.Security.SecurityException)
        {
            this.Dispose();

            return new FanStatus(FanState.Offline);
        }
    }

    public void Dispose()
    {
        this.pipe?.Dispose();
        this.pipe = null;
    }
}
