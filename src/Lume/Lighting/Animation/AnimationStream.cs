using System.Diagnostics;
using System.IO;
using Lume.Lighting.Aura;
using Lume.Lighting.Profiles;
using Lume.Lighting.Usb;
using Lume.Shared;
using AuraController = Lume.Lighting.Aura.Aura;

namespace Lume.Lighting.Animation;

internal static class AnimationStream
{
    public const int Fps = 30;

    public static void Run(
        BoardInfo board,
        LightingSetup profile,
        EventWaitHandle stop,
        Action<int, string, LightingSupport> started,
        Measurement? measurement = null)
    {
        if (board.Vendor != BoardVendor.Asus)
        {
            using var controller = UsbLighting.Open(board);

            controller.Start(profile);
            started(controller.Count, controller.Description, controller.Support);
            Animate(stop, controller.Render, null, measurement);

            return;
        }

        using var stream = AuraController.Open(out var layout);
        var animations = AuraProtocol.CreateAnimations(profile, layout);

        foreach (var report in AuraProtocol.Encode(profile, layout, animations))
        {
            stream.Write(report);
        }

        Thread.Sleep(250);

        if (!AuraController.Matches(stream, layout, profile))
        {
            throw LightingError.Io("ConfirmHeadersFailed");
        }

        started(layout.Headers.Count, layout.Description, LightingSupport.Full);

        int Render(double time)
        {
            int sent = 0;

            foreach (var animation in animations)
            {
                var reports = animation.Render(time);

                foreach (var report in reports)
                {
                    stream.Write(report);
                }

                sent += reports.Length;
            }

            return sent;
        }

        Animate(stop, Render, () => AuraController.Matches(stream, layout, profile, verifyColors: false), measurement);
    }

    private static void Animate(EventWaitHandle stop, Func<double, int> render, Func<bool>? verify, Measurement? measurement)
    {
        using var timer = new FrameTimer(stop);
        var clock = Stopwatch.StartNew();
        long frame = 1;
        double nextCheck = 3;
        double previous = 0;

        while (true)
        {
            double delay = frame * 1000.0 / Fps - clock.Elapsed.TotalMilliseconds;

            if (!timer.WaitForFrame(delay))
            {
                return;
            }

            double time = clock.Elapsed.TotalSeconds;

            if (time - previous > 1)
            {
                throw new IOException("Resuming lighting.");
            }

            if (verify != null && time >= nextCheck)
            {
                if (!verify())
                {
                    throw new IOException("Direct mode interrupted.");
                }

                nextCheck = time + 3;
            }

            long index = Math.Max(frame, (long)(time * Fps));
            long start = Stopwatch.GetTimestamp();
            int sent = render(time);

            if (measurement != null && measurement.Record(time, time - previous, index - frame, sent, Stopwatch.GetElapsedTime(start).TotalMilliseconds))
            {
                return;
            }

            previous = time;
            frame = index + 1;
        }
    }
}
