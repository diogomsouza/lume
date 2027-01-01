using System;
using System.IO;
using Lume.Shared;

namespace Lume.Fans.Ventilation;

// One instance per session. Only the process that captured the values can call SetDefault.
internal sealed class FanSession(IFanDevice device)
{
    private readonly IFanDevice device = device;
    private readonly int[] target = new int[3];
    private FanPlan current;
    private FanReading initial;
    private int owned;
    private bool ready;
    private bool closed;

    public bool Closed => this.closed;

    private static FanState Check(FanReading reading, int mask)
    {
        if (reading.Banks == FanBanks.Asus && reading.Sources.Contains(0x0B))
        {
            return FanState.Restart;
        }

        if (!reading.Valid || !reading.Healthy)
        {
            return FanState.SensorFault;
        }

        for (int i = 0; i < 3; i++)
        {
            if (reading.Includes(i) && reading.Automatic(i) == ((mask & (1 << i)) != 0))
            {
                return FanState.Restart;
            }
        }

        return FanState.Ready;
    }

    // Increase speed immediately and reduce it gradually to prevent oscillation.
    internal static int Turbo(int temperature, int previous)
    {
        int percent = Math.Clamp(75 + (temperature - 45), 75, 100);

        return Math.Max(percent, previous - 4);
    }

    public FanStatus Exchange(FanPlan? request)
    {
        if (this.closed || request is { Valid: false })
        {
            throw new InvalidOperationException("Invalid fan control session.");
        }

        var state = this.device.Availability;

        if (state != FanState.Ready)
        {
            return this.Fail(state);
        }

        if (!this.ready && this.device.Pending != 0)
        {
            return this.Fail(FanState.Recovery);
        }

        var reading = this.device.Read();

        if (reading.State == FanState.Unsupported)
        {
            return this.Fail(FanState.Unsupported);
        }

        if (reading.State == FanState.Monitoring && !this.ready)
        {
            // No request, including a forged profile, can acquire an unmapped channel.
            return new FanStatus(FanState.Monitoring, default, reading.Rpm[0], reading.Rpm[1], reading.Rpm[2], reading.Rpm[3], Generic: reading.Generic);
        }

        state = Check(reading, this.owned);

        if (state != FanState.Ready)
        {
            return this.Fail(state);
        }
        // The first message after reconnecting must be a query.
        if (!this.ready && request.HasValue)
        {
            return this.Fail(FanState.Offline);
        }

        if (!this.ready)
        {
            this.initial = reading;
            this.ready = true;
        }
        else if (!this.Unchanged(reading))
        {
            return this.Fail(FanState.Restart);
        }

        // Verify all previously acquired outputs before changing any of them.
        for (int i = 0; i < 3; i++)
        {
            if ((this.owned & (1 << i)) != 0 && !Confirmed(reading, i, this.target[i]))
            {
                return this.Fail(FanState.SensorFault);
            }
        }

        var next = request ?? this.current;

        // The service is the authority even for a stale or malformed client.
        if (next.Only(reading.Channels) != next)
        {
            return this.Fail(FanState.Unsupported);
        }

        int nextMask = 0;
        bool changed = false;

        for (int i = 0; i < 3; i++)
        {
            int bit = 1 << i;
            bool manual = (this.owned & bit) != 0;

            int percent = next[i] switch
            {
                FanMode.Normal => 0,
                FanMode.Turbo => Turbo(reading.Temperature, this.target[i]),
                FanMode.Full => 100,
                _ => throw new InvalidDataException()
            };

            if (percent > 0)
            {
                nextMask |= bit;
            }

            if (this.target[i] == percent)
            {
                continue;
            }

            state = this.device.Availability;

            if (state != FanState.Ready)
            {
                return this.Fail(state);
            }

            if (!manual)
            {
                // Record the channel before the first write to handle partial failures.
                this.device.Pending = this.owned | bit;
                this.owned |= bit;
            }

            this.device.Set(i, percent == 0 ? null : percent);

            this.target[i] = percent;
            changed = true;
        }

        if (changed)
        {
            reading = this.device.Read();
            state = Check(reading, nextMask);

            if (state != FanState.Ready)
            {
                return this.Fail(state);
            }

            if (!this.Unchanged(reading))
            {
                return this.Fail(FanState.Restart);
            }

            for (int i = 0; i < 3; i++)
            {
                if (this.target[i] != 0 && !Confirmed(reading, i, this.target[i]))
                {
                    return this.Fail(FanState.SensorFault);
                }
            }

            if (this.owned != nextMask)
            {
                this.device.Pending = nextMask;
                this.owned = nextMask;
            }
        }

        this.current = next;

        return new FanStatus(reading.Channels == 7 ? FanState.Ready : FanState.Partial,
            this.current,
            reading.Rpm[0],
            reading.Rpm[1],
            reading.Rpm[2],
            reading.Rpm[3],
            reading.Channels);
    }

    private static bool Confirmed(FanReading reading, int index, int percent)
    {
        return reading.Manual(index) && Math.Abs(reading.Commands[index] - percent * 2.55) <= 1.1;
    }

    private bool Unchanged(FanReading reading)
    {
        return reading.Channels == this.initial.Channels && reading.Banks == this.initial.Banks &&
            reading.Sources.SequenceEqual(this.initial.Sources) &&
            Enumerable.Range(0, 3).All(i => reading.Manual(i) || reading.Modes[i] == this.initial.Modes[i]);
    }

    private FanStatus Fail(FanState reason)
    {
        this.Stop();

        return new FanStatus(reason);
    }

    public void Stop()
    {
        if (this.closed)
        {
            return;
        }

        this.closed = true;

        if (this.owned == 0)
        {
            this.device.Close();

            return;
        }

        // A failed RPM sensor or an inaccessible EC must not prevent release.
        var last = this.device.Read(controlsOnly: true);
        bool stillOwner = true;
        int released = 0;
        Exception? releaseError = null;

        for (int i = 0; i < 3; i++)
        {
            if ((this.owned & (1 << i)) == 0)
            {
                continue;
            }

            if (last.Banks == this.initial.Banks && last.Channels == this.initial.Channels && last.Sources[i] == this.initial.Sources[i] && last.Manual(i))
            {
                try
                {
                    this.device.Set(i, null);

                    released |= 1 << i;
                }
                catch (Exception error)
                {
                    // A failure on one channel must not prevent the others from being released.
                    releaseError ??= error;
                }
            }
            else
            {
                // Firmware may have reclaimed the channel. Close also writes the previous values.
                stillOwner = false;
            }
        }

        var actual = this.device.Read(controlsOnly: true);

        if (actual.Banks != this.initial.Banks || actual.Channels != this.initial.Channels || Enumerable.Range(0, 3)
            .Any(i =>
                (this.owned & (1 << i)) != 0 &&
                (!actual.Automatic(i) || ((released & (1 << i)) != 0 && (actual.Modes[i] != this.initial.Modes[i] || actual.Sources[i] != this.initial.Sources[i])))))
        {
            throw new IOException("The controller did not confirm the return to firmware control.", releaseError);
        }

        this.device.Pending = 0;

        if (stillOwner)
        {
            this.device.Close();
        }
        // If the source changed, exiting releases the handles without writing to the chip again.
    }

    // A new instance cannot access the private values of the previous instance.
    // Never treat the detected manual mode as the default. Only raise flagged outputs.
    public static bool Recover(IFanDevice board)
    {
        int mask = board.Pending;

        if (mask == 0)
        {
            return true;
        }

        if (mask is < 1 or > 7 || board.Availability != FanState.Ready)
        {
            return false;
        }

        var sample = board.Read(controlsOnly: true);

        if (!sample.Valid || (sample.Channels & mask) != mask || board.Pending != mask)
        {
            return false;
        }

        int remaining = mask;

        for (int i = 0; i < 3; i++)
        {
            int bit = 1 << i;

            if ((mask & bit) == 0)
            {
                continue;
            }

            if (sample.Automatic(i))
            {
                remaining &= ~bit;
            }
            else if (board.Availability == FanState.Ready)
            {
                board.Set(i, 100);
            }
        }

        board.Pending = remaining;

        if (remaining == 0)
        {
            board.Close();

            return true;
        }
        // Do not call Close here. It would restore the manual PWM value found after the failure.
        var result = board.Read(controlsOnly: true);

        if (!result.Valid || result.Channels != sample.Channels || Enumerable.Range(0, 3).Any(i => (remaining & (1 << i)) != 0 && !Confirmed(result, i, 100)))
        {
            throw new IOException("Could not confirm emergency fan speed.");
        }

        return false;
    }
}
