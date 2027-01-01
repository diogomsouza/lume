using System.Management;
using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;
using Lume.Shared;

namespace Lume.Fans.Temperatures;

// Read-only process. Do not open the Super I/O chip or any fan controls.
internal sealed class TemperatureSensors : IDisposable
{
    private readonly Computer computer = new() { IsCpuEnabled = true };
    private Task<TemperatureSample[]>? diskQuery;
    private TemperatureSample[] disks = [];
    private long diskStart = -30000;
    private long lastDiskSample = -30000;

    internal TemperatureSensors()
    {
        this.computer.Open();

        try
        {
            this.computer.IsMemoryEnabled = true;
        }
        catch (Exception error)
        {
            Program.Log(error);
        }
    }

    internal TemperatureSample[] Read()
    {
        var samples = new List<TemperatureSample>();
        long now = Environment.TickCount64;

        if (this.diskQuery is { IsCompleted: true } query)
        {
            if (query.IsCompletedSuccessfully)
            {
                this.disks = query.Result;
                this.lastDiskSample = this.diskStart;
            }
            else
            {
                _ = query.Exception;
                this.disks = [];
            }

            this.diskQuery = null;
        }

        if (this.diskQuery == null && now - this.diskStart >= 15000)
        {
            this.diskStart = now;
            this.diskQuery = Task.Run(ReadStorage);
        }

        if (now - this.lastDiskSample < 30000)
        {
            samples.AddRange(this.disks);
        }

        foreach (var hardware in this.computer.Hardware)
        {
            if (hardware.HardwareType is not (HardwareType.Cpu or HardwareType.Memory))
            {
                continue;
            }

            try
            {
                hardware.Update();

                foreach (var sensor in hardware.Sensors)
                {
                    if (sensor.SensorType != SensorType.Temperature || sensor.Value is not (> 0 and <= 125))
                    {
                        continue;
                    }

                    if (hardware.HardwareType == HardwareType.Memory)
                    {
                        // Alarm thresholds and resolution also use the Temperature sensor type.
                        if (sensor.Name.StartsWith("DIMM #", StringComparison.Ordinal) &&
                            int.TryParse(sensor.Name.AsSpan(6), out int slot))
                        {
                            samples.Add(new(TemperatureKind.Memory, slot, $"Module {slot + 1}", sensor.Value.Value));
                        }

                        continue;
                    }

                    var (kind, name) = sensor.Name switch
                    {
                        "CPU Package" or "Core (Tctl/Tdie)" or "Core (Tctl)" => (TemperatureKind.Package, sensor.Name),
                        "Core Max" => (TemperatureKind.Hottest, "Hottest core"),
                        "Core Average" => (TemperatureKind.Average, "Average core temperature"),
                        var n when n.StartsWith("P-Core #", StringComparison.Ordinal) => (TemperatureKind.PerformanceCore, n),
                        var n when n.StartsWith("E-Core #", StringComparison.Ordinal) => (TemperatureKind.EfficiencyCore, n),
                        var n when n.StartsWith("CPU Core #", StringComparison.Ordinal) => (TemperatureKind.Core, n),
                        _ => (TemperatureKind.Core, "")
                    };

                    if (name.Length > 0 && !name.Contains("Distance to", StringComparison.OrdinalIgnoreCase))
                    {
                        samples.Add(new(kind, sensor.Index, name.Replace("#", ""), sensor.Value.Value));
                    }
                }
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                // Skip unavailable samples. The UI retains only the previous minimum and maximum.
            }
        }

        return samples.ToArray();
    }

    private static TemperatureSample[] ReadStorage()
    {
        // Use the same provider as Get-StorageReliabilityCounter without launching PowerShell.
        const string scope = @"root\Microsoft\Windows\Storage";
        const string method = "GetStorageReliabilityCounter";
        using var searcher = new ManagementObjectSearcher(scope, "SELECT * FROM MSFT_PhysicalDisk");
        using var provider = new ManagementClass(scope + ":PS_StorageCmdlets");
        using var devices = searcher.Get();
        var readings = new List<TemperatureSample>();

        foreach (ManagementObject drive in devices)
        {
            using (drive)
            {
                try
                {
                    if (!int.TryParse(drive["DeviceId"] as string, out int id))
                    {
                        continue;
                    }

                    using var input = provider.GetMethodParameters(method);
                    input["PhysicalDisk"] = drive;
                    using var output = provider.InvokeMethod(method, input, null);

                    if (output["StorageReliabilityCounter"] is not ManagementBaseObject counter)
                    {
                        continue;
                    }

                    using (counter)
                    {
                        int temperature = Convert.ToInt32(counter["Temperature"]);

                        if (temperature is > 0 and <= 125)
                        {
                            bool ssd = Convert.ToInt32(drive["MediaType"]) == 4 || Convert.ToInt32(drive["BusType"]) == 17;
                            string name = (drive["FriendlyName"] as string)?.Trim() ?? "";

                            readings.Add(new(ssd ? TemperatureKind.Ssd : TemperatureKind.Drive, id, name.Length == 0 ? $"Drive {id}" : name, temperature));
                        }
                    }
                }
                catch (Exception error) when (error is ManagementException or COMException or UnauthorizedAccessException)
                {
                    // USB or disconnected drives may lack counters.
                }
            }
        }

        return readings.ToArray();
    }

    public void Dispose() => this.computer.Close();
}
