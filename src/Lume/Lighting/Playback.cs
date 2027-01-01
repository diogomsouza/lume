using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text.Json;
using Lume.Lighting.Animation;
using Lume.Lighting.Profiles;
using Lume.Storage;
using AuraController = Lume.Lighting.Aura.Aura;

namespace Lume.Lighting;

internal static class Playback
{
    private const string controller = @"Local\Lume-Aura-Controller";
    private const string stopName = @"Local\Lume-Aura-Stop";
    private const string readyName = @"Local\Lume-Aura-Active";
    private const string summaryName = @"Local\Lume-Aura-Info";

    public static bool IsActive
    {
        get
        {
            if (!EventWaitHandle.TryOpenExisting(readyName, out var ready))
            {
                return false;
            }

            using (ready)
            {
                return ready.WaitOne(0);
            }
        }
    }

    public static void Stop()
    {
        if (EventWaitHandle.TryOpenExisting(stopName, out var stop))
        {
            using (stop)
            {
                stop.Set();
            }
        }

        using var gate = new Mutex(false, controller);

        if (!Acquire(gate, 4000))
        {
            throw LightingError.Io("ControllerBusy");
        }

        gate.ReleaseMutex();
    }

    private static bool Acquire(Mutex gate, int timeout)
    {
        try
        {
            return gate.WaitOne(timeout);
        }
        catch (AbandonedMutexException)
        {
            return true;
        }
    }

    // Other readers also receive HID responses. During animation, the window
    // only reads the summary published by the process that owns the USB device.
    public static (int Count, string Description, bool Matches) Inspect(LightingSetup? profile = null)
    {
        using var gate = new Mutex(false, controller);

        for (int attempt = 0; attempt < 40; attempt++)
        {
            if (IsActive)
            {
                try
                {
                    using var shared = MemoryMappedFile.OpenExisting(summaryName, MemoryMappedFileRights.Read);
                    using var reader = new BinaryReader(shared.CreateViewStream(0, 0, MemoryMappedFileAccess.Read));
                    int count = reader.ReadByte();

                    return (count, reader.ReadString(), profile?.Streaming == true
                        && (!profile.Individual || profile.Channels.Length == count));
                }
                catch (FileNotFoundException)
                {
                    throw LightingError.Io("OtherVersion");
                }
            }

            if (Acquire(gate, 100))
            {
                try
                {
                    using var stream = AuraController.Open(out var layout);
                    bool matches = profile is { Streaming: false } && AuraController.Matches(stream, layout, profile);

                    return (layout.Headers.Count, layout.Description, matches);
                }
                finally
                {
                    gate.ReleaseMutex();
                }
            }
        }

        throw LightingError.Io("ControllerBusy");
    }

    public static void Apply(LightingSetup profile)
    {
        Stop();

        try
        {
            if (profile.Streaming)
            {
                Start(profile);
            }
            else
            {
                Run(profile, save: true);
            }
        }
        catch
        {
            try
            {
                var saved = LightingStore.Load();

                if (saved.Streaming)
                {
                    Start(saved);
                }
                else
                {
                    Run(saved, save: false);
                }
            }
            catch (Exception error)
            {
                Program.Log($"Could not resume the previous profile. {error.Message}");
            }

            throw;
        }
    }

    private static void Start(LightingSetup profile)
    {
        string signal = Guid.NewGuid().ToString("N");
        using var confirmed = new EventWaitHandle(false, EventResetMode.ManualReset, signal);
        var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };

        info.ArgumentList.Add("--play");
        info.ArgumentList.Add(signal);
        info.ArgumentList.Add(JsonSerializer.Serialize(profile));

        using var child = Process.Start(info) ?? throw LightingError.Io("AnimationFailed");

        for (int i = 0; i < 100; i++)
        {
            if (confirmed.WaitOne(80))
            {
                return;
            }

            if (child.HasExited)
            {
                throw LightingError.Io("DirectControlFailed");
            }
        }

        Stop();

        throw LightingError.Timeout("AnimationTimeout");
    }

    public static void Run(LightingSetup profile, bool save, EventWaitHandle? confirmed = null, Measurement? measurement = null)
    {
        using var gate = new Mutex(false, controller);

        if (!Acquire(gate, IsActive ? 0 : 4000))
        {
            if (!save && measurement == null)
            {
                return;
            }

            throw LightingError.Io("SessionActive");
        }

        try
        {
            using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, stopName);
            using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, readyName);
            using var shared = profile.Streaming ? MemoryMappedFile.CreateOrOpen(summaryName, 1024) : null;

            stop.Reset();

            bool started = false;
            int failures = 0;

            while (!stop.WaitOne(0))
            {
                try
                {
                    if (!profile.Streaming)
                    {
                        AuraController.Apply(profile);

                        if (save)
                        {
                            LightingStore.Save(profile);
                        }

                        Program.Log("Lighting profile confirmed.");

                        return;
                    }

                    AnimationStream.Run(profile, stop, layout =>
                    {
                        using (var writer = new BinaryWriter(shared!.CreateViewStream()))
                        {
                            writer.Write((byte)layout.Headers.Count);
                            writer.Write(layout.Description);
                        }

                        if (!started && save)
                        {
                            LightingStore.Save(profile);
                        }

                        started = true;
                        ready.Set();

                        confirmed?.Set();
                        Program.Log("Lighting animation active.");
                    }, measurement);

                    return;
                }
                catch (Exception error) when (measurement == null && error is IOException or TimeoutException)
                {
                    ready.Reset();

                    failures++;

                    if (!started && failures >= (save ? 2 : 10))
                    {
                        throw;
                    }

                    if (failures == 1)
                    {
                        Program.Log($"Waiting for the controller. {error.Message}");
                    }

                    if (stop.WaitOne(failures < 5 ? 1000 : 5000))
                    {
                        return;
                    }
                }
            }
        }
        finally
        {
            gate.ReleaseMutex();
        }
    }
}
