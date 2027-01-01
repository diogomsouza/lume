using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text.Json;
using Lume.Lighting.Animation;
using Lume.Lighting.Profiles;
using Lume.Lighting.Usb;
using Lume.Shared;
using Lume.Storage;
using AuraController = Lume.Lighting.Aura.Aura;

namespace Lume.Lighting;

internal static class Playback
{
    private const string controller = @"Local\Lume-Aura-Controller";
    private const string stopName = @"Local\Lume-Aura-Stop";
    private const string readyName = @"Local\Lume-Aura-Active";
    private const string summaryName = @"Local\Lume-Aura-Info";

    internal static BoardInfo Board { get; } = BoardInfo.Read();

    internal static bool NeedsStream(LightingSetup profile)
    {
        static bool Animated(Profile output) => output.Enabled && output.Mode != 1;

        return Board.Vendor is BoardVendor.Gigabyte or BoardVendor.Msi
            ? (profile.Individual ? profile.Channels.Any(Animated) : Animated(profile.Shared))
            : profile.Streaming;
    }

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
    public static (int Count, string Description, bool? Matches, LightingSupport Support) Inspect(LightingSetup? profile = null)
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

                    string description = reader.ReadString();
                    var support = (LightingSupport)reader.ReadByte();

                    if (count is < 1 or > 3 || !Enum.IsDefined(support))
                    {
                        throw LightingError.Io("OtherVersion");
                    }

                    return (count, description, profile != null && NeedsStream(profile)
                        && (!profile.Individual || profile.Channels.Length == count), support);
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
                    if (Board.Vendor != BoardVendor.Asus)
                    {
                        using var controller = UsbLighting.Open(Board);

                        return (controller.Count, controller.Description, null, controller.Support);
                    }

                    using var stream = AuraController.Open(out var layout);
                    bool matches = profile is { Streaming: false } && AuraController.Matches(stream, layout, profile);

                    return (layout.Headers.Count, layout.Description, matches, LightingSupport.Full);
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
            if (NeedsStream(profile))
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

                if (NeedsStream(saved))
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
            bool streaming = NeedsStream(profile);
            using var shared = streaming ? MemoryMappedFile.CreateOrOpen(summaryName, 1024) : null;

            stop.Reset();

            bool started = false;
            int failures = 0;

            while (!stop.WaitOne(0))
            {
                try
                {
                    if (!streaming)
                    {
                        if (Board.Vendor == BoardVendor.Asus)
                        {
                            AuraController.Apply(profile);
                        }
                        else
                        {
                            using var device = UsbLighting.Open(Board);

                            device.Start(profile);
                        }

                        if (save)
                        {
                            LightingStore.Save(profile);
                        }

                        Program.Log(Board.Vendor == BoardVendor.Asus ? "Lighting profile confirmed." : "Lighting profile sent.");

                        return;
                    }

                    AnimationStream.Run(Board, profile, stop, (count, description, support) =>
                    {
                        using (var writer = new BinaryWriter(shared!.CreateViewStream()))
                        {
                            writer.Write((byte)count);
                            writer.Write(description);
                            writer.Write((byte)support);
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
