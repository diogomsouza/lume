using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Lume.Lighting.Animation;

// This process-local timer leaves the global Windows timer resolution unchanged.
internal sealed partial class FrameTimer : WaitHandle
{
    private const uint highResolution = 2;
    private const uint synchronizeAndModify = 0x00100002;
    private readonly WaitHandle[] handles;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial SafeWaitHandle CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int SetWaitableTimer(
        SafeWaitHandle handle,
        in long dueTime,
        int period,
        nint callback,
        nint state,
        int resume);

    public FrameTimer(EventWaitHandle stop)
    {
        this.SafeWaitHandle = CreateWaitableTimerExW(0, 0, highResolution, synchronizeAndModify);

        if (this.SafeWaitHandle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        this.handles = [stop, this];
    }

    public bool WaitForFrame(double milliseconds)
    {
        if (milliseconds <= 0)
        {
            return !this.handles[0].WaitOne(0);
        }

        long relativeTicks = -Math.Max(1, (long)(milliseconds * TimeSpan.TicksPerMillisecond));

        if (SetWaitableTimer(this.SafeWaitHandle, in relativeTicks, 0, 0, 0, 0) == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        return WaitAny(this.handles) == 1;
    }
}
