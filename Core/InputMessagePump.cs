using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LiftClick.Core;

/// <summary>
/// Drain pending HID reports before the next movement correction. A finger-up
/// report and a speed tick must never be handled by competing threads.
/// </summary>
internal sealed class InputMessagePump : IDisposable
{
    private const uint InputAvailable = 4, AllInput = 0x04ff;
    private const uint HighResolution = 2, TimerAccess = 0x00100002;
    private readonly SafeWaitHandle _timer = CreateWaitableTimerExW(0, null, HighResolution, TimerAccess);

    internal bool DispatchPending()
    {
        while (PeekMessageW(out var message, 0, 0, 0, 1))
        {
            if (message.Id == 0x0012) return false; // WM_QUIT
            DispatchMessageW(ref message);
        }
        return true;
    }

    internal void Wait(double delayMs)
    {
        if (delayMs <= 0) return;
        long due = -Math.Max(1L, (long)Math.Round(delayMs * 10_000));
        if (!_timer.IsInvalid && SetWaitableTimer(_timer, ref due, 0, 0, 0, false))
        {
            nint handle = _timer.DangerousGetHandle();
            uint result = MsgWaitForMultipleObjectsEx(1, ref handle, uint.MaxValue, AllInput, InputAvailable);
            GC.KeepAlive(_timer);
            if (result != uint.MaxValue) return;
        }
        // Fall back to a normal message wait without changing the system timer resolution.
        nint none = 0;
        MsgWaitForMultipleObjectsEx(0, ref none, (uint)Math.Ceiling(delayMs), AllInput, InputAvailable);
    }

    public void Dispose() => _timer.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nint WParam, LParam;
        public uint Time;
        public NativeMethods.POINT Point;
        public uint Private;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool PeekMessageW(out Message message, nint hwnd, uint min, uint max, uint remove);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint DispatchMessageW(ref Message message);

    [DllImport("user32.dll")]
    private static extern uint MsgWaitForMultipleObjectsEx(uint count, ref nint handle, uint timeout, uint mask, uint flags);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern SafeWaitHandle CreateWaitableTimerExW(nint attributes, string? name, uint flags, uint access);

    [DllImport("kernel32.dll")]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long due, int period, nint callback,
        nint argument, bool resume);
}
