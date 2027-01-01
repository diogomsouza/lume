using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Windows.Threading;
using Lume.Shared;
using static Lume.Localization.Localizer;

namespace Lume.ServiceClient;

internal sealed class TemperatureMonitor : IDisposable
{
    private readonly DispatcherTimer timer = new();
    private NamedPipeClientStream? pipe;
    private bool disposed;
    private string statusKey = "CheckingSensors";

    internal ObservableCollection<TemperatureRow> Rows { get; } = [];

    internal event Action? Updated;

    internal DateTime? Started { get; private set; }

    internal int? Cpu { get; private set; }

    internal int? Ram { get; private set; }

    internal int? Ssd { get; private set; }

    internal bool Waiting { get; private set; } = true;

    internal string Status => this.statusKey == "ExtremesSince" ? T(this.statusKey, this.Started!.Value) : T(this.statusKey);

    internal static string Display(int? value) => value.HasValue ? $"{value} °C" : "—";

    internal void Start()
    {
        this.timer.Tick += this.Poll;
        this.Poll(null, EventArgs.Empty);
    }

    private async void Poll(object? sender, EventArgs args)
    {
        this.timer.Stop();

        TemperatureSample[]? samples = null;

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(this.pipe == null ? 22 : 7));
            var connection = this.pipe;

            if (connection == null)
            {
                connection = ServicePipe.Create(TemperatureProtocol.PipeName);
                this.pipe = connection;
                await ServicePipe.Connect(connection, timeout.Token);
            }

            await connection.WriteAsync(new byte[] { TemperatureProtocol.Poll }, timeout.Token);

            var frame = await TemperatureProtocol.ReadAsync(connection, timeout.Token);
            samples = TemperatureProtocol.Decode(frame);
        }
        catch (Exception error) when (error is IOException or TimeoutException or OperationCanceledException or JsonException
            or InvalidOperationException or UnauthorizedAccessException or InvalidDataException or System.Security.SecurityException
            or Win32Exception)
        {
            this.pipe?.Dispose();
            this.pipe = null;
        }

        if (!this.disposed)
        {
            this.Apply(samples);

            this.timer.Interval = TimeSpan.FromSeconds(samples == null ? 5 : 2);
            this.timer.Start();
        }
    }

    internal void Apply(TemperatureSample[]? samples)
    {
        var seen = new HashSet<TemperatureRow>();

        foreach (var sample in samples ?? [])
        {
            if (sample.Value is not (> 0 and <= 125) || !Enum.IsDefined(sample.Kind) || string.IsNullOrWhiteSpace(sample.Name))
            {
                continue;
            }

            var row = this.Rows.FirstOrDefault(r => r.Kind == sample.Kind && r.Index == sample.Index && r.Name == sample.Name);

            if (row == null)
            {
                row = new TemperatureRow(sample);
                this.Rows.Add(row);
            }

            row.Update(sample.Value);
            seen.Add(row);
        }

        foreach (var row in this.Rows)
        {
            if (!seen.Contains(row))
            {
                row.Update(null);
            }
        }

        this.Cpu = this.Highest(TemperatureKind.Package);
        this.Ram = this.Highest(TemperatureKind.Memory);
        this.Ssd = this.Highest(TemperatureKind.Ssd);

        if (seen.Count > 0)
        {
            this.Started ??= DateTime.Now;
        }

        this.Waiting = false;
        this.statusKey = samples == null ? "MonitorOffline" : seen.Count == 0 ? "NoSensors" : "ExtremesSince";

        this.Updated?.Invoke();
    }

    private int? Highest(TemperatureKind kind)
    {
        var max = this.Rows.Where(r => r.Kind == kind).Max(r => r.Current);

        return max.HasValue ? (int)Math.Round(max.Value, MidpointRounding.AwayFromZero) : null;
    }

    public void Dispose()
    {
        this.disposed = true;
        this.timer.Stop();

        this.timer.Tick -= this.Poll;
        this.pipe?.Dispose();
        this.pipe = null;
    }
}
