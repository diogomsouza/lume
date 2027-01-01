using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Lume.Lighting.Profiles;
using Lume.Storage;

namespace Lume.Lighting;

internal sealed class Measurement : IDisposable
{
    private readonly Process process = Process.GetCurrentProcess();
    private readonly List<double> writes = new(1024);
    private readonly List<double> intervals = new(1024);
    private TimeSpan initialCpu;
    private long initialAllocation;
    private double started;
    private double elapsed;
    private int reports;
    private long missed;
    private long peakResident;
    private long peakPrivate;

    public static void Run(byte mode)
    {
        var profile = LightingStore.Load().Shared with { Enabled = true, Mode = mode, Speed = 1 };
        using var measurement = new Measurement();

        Playback.Run(new LightingSetup(profile), save: false, measurement: measurement);

        if (measurement.elapsed < 30)
        {
            throw new IOException("Measurement interrupted.");
        }

        measurement.WriteResult(mode);
    }

    public bool Record(
        double now,
        double interval,
        long skipped,
        int packets,
        double writeMs)
    {
        if (this.started == 0)
        {
            if (now >= 3)
            {
                this.initialCpu = this.process.TotalProcessorTime;
                this.initialAllocation = GC.GetTotalAllocatedBytes(true);
                this.started = now;
            }

            return false;
        }

        this.elapsed = now - this.started;
        this.intervals.Add(interval * 1000);

        this.reports += packets;
        this.missed += skipped;

        if (packets > 0)
        {
            this.writes.Add(writeMs);
        }

        if (this.intervals.Count % 30 == 1)
        {
            this.process.Refresh();

            this.peakResident = Math.Max(this.peakResident, this.process.WorkingSet64);
            this.peakPrivate = Math.Max(this.peakPrivate, this.process.PrivateMemorySize64);
        }

        return this.elapsed >= 30;
    }

    private void WriteResult(byte mode)
    {
        double cpu = (this.process.TotalProcessorTime - this.initialCpu).TotalSeconds;
        long allocated = GC.GetTotalAllocatedBytes(true) - this.initialAllocation;

        this.intervals.Sort();
        this.writes.Sort();

        var result = new
        {
            Mode = mode,
            Seconds = this.elapsed,
            LogicalProcessors = Environment.ProcessorCount,
            CpuPercent = 100 * cpu / this.elapsed / Environment.ProcessorCount,
            PeakWorkingMiB = this.peakResident / 1048576.0,
            PeakPrivateMiB = this.peakPrivate / 1048576.0,
            AllocatedBytesPerSecond = allocated / this.elapsed,
            UpdatesPerSecond = this.intervals.Count / this.elapsed,
            TransmittedPerSecond = this.writes.Count / this.elapsed,
            Missed = this.missed,
            IntervalP95Ms = this.intervals[this.intervals.Count * 95 / 100],
            WriteP95Ms = this.writes[this.writes.Count * 95 / 100],
            Reports = this.reports,
            FrameKBps = this.reports * 65 / this.elapsed / 1000
        };

        File.WriteAllText(Path.Combine(AppPaths.DataFolder, $"medicao-{mode}.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
    }

    public void Dispose() => this.process.Dispose();
}
