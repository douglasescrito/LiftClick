using System.Drawing;
using System.Runtime.InteropServices;

namespace LiftClick.Core;

internal interface IPointerPlatform
{
    bool Read(out Point point);
    bool Move(Point point);
    bool MyToolsBoostActive { get; }
    bool ButtonDown { get; }
    Rectangle Desktop { get; }
    (Rectangle Bounds, double Scale) Display(Point point);
    Rectangle[] Nearby(Point point, double scale, Rectangle bounds, int dx, int dy);
    void ClearTargets();
}

/// <summary>One input-thread owner for both constant and adaptive pointer speed.</summary>
internal sealed class PointerSpeed(IPointerPlatform platform)
{
    private const int AdaptiveJumpLimit = 240;
    private const int FixedJumpLimit = 220;
    private readonly AdaptivePointer _curve = new();
    private Point? _previous;
    private int _lastDx, _lastDy, _lastSide;
    private double _remainderX, _remainderY, _lastMoveMs, _nextOwnerCheck;
    private bool _adaptive, _hasMotion;
    private double _maximum = 1;
    private volatile bool _managed;
    internal bool ManagedByMyTools => _managed;
    internal double LastMoveMs => _lastMoveMs;
    internal event Action<bool>? OwnerChanged;

    private bool CheckOwner(double nowMs)
    {
        _nextOwnerCheck = nowMs + 350;
        bool active = platform.MyToolsBoostActive;
        if (_managed != active)
        {
            _managed = active;
            Reset();
            OwnerChanged?.Invoke(active);
        }
        return active;
    }

    internal void Reset()
    {
        if (_previous is null) return;
        _previous = null;
        _hasMotion = false;
        _lastDx = _lastDy = _lastSide = 0;
        _remainderX = _remainderY = 0;
        _curve.Reset();
        platform.ClearTargets();
    }

    internal void Tick(LiftClickSettings settings, double nowMs, bool gestureInProgress)
    {
        if (nowMs >= _nextOwnerCheck) CheckOwner(nowMs);
        if (_maximum != settings.PointerSpeed || _adaptive != settings.AdaptivePrecision)
        {
            Reset();
            (_maximum, _adaptive) = (settings.PointerSpeed, settings.AdaptivePrecision);
        }
        if (_managed || _maximum <= 1.01 || !double.IsFinite(_maximum) ||
            (_adaptive && gestureInProgress) || !platform.Read(out var current))
        {
            Reset();
            return;
        }
        if (_previous is not { } previous)
        {
            _previous = current;
            return;
        }
        int dx = current.X - previous.X, dy = current.Y - previous.Y;
        if (dx == 0 && dy == 0)
        {
            if (_adaptive && _hasMotion && nowMs - _lastMoveMs > 60)
            {
                Reset();
                _previous = current;
            }
            return;
        }

        _lastMoveMs = nowMs;
        int jumpLimit = _adaptive ? AdaptiveJumpLimit : FixedJumpLimit;
        if (Math.Abs(dx) > jumpLimit || Math.Abs(dy) > jumpLimit || (_adaptive && platform.ButtonDown))
        {
            Reset();
            _previous = current;
            return;
        }

        double gain = _maximum;
        if (_adaptive)
        {
            var (bounds, scale) = platform.Display(current);
            if (!bounds.Contains(previous) || !bounds.Contains(current))
            {
                Reset();
                _previous = current;
                return;
            }
            _hasMotion = true;
            var targets = platform.Nearby(current, scale, bounds, dx, dy);
            gain = _curve.Gain(current, dx, dy, nowMs, scale, _maximum, targets, bounds);
            // At full gain, include forward travel that arrived during sampling.
            // During fine adjustments, the exact-position check below takes priority.
            if (gain == _maximum)
            {
                if (!platform.Read(out var travel))
                {
                    Reset();
                    return;
                }
                if (travel != current)
                {
                    int moreX = travel.X - current.X, moreY = travel.Y - current.Y;
                    if (!bounds.Contains(travel) || moreX * dx + moreY * dy <= 0 ||
                        Math.Abs(dx + moreX) > AdaptiveJumpLimit || Math.Abs(dy + moreY) > AdaptiveJumpLimit)
                    {
                        Reset();
                        return;
                    }
                    current = travel;
                    dx += moreX;
                    dy += moreY;
                }
            }
            int side = Math.Sign(gain - 1);
            if (_lastSide != side) _remainderX = _remainderY = 0;
            if (_lastDx * dx < 0) _remainderX = 0;
            if (_lastDy * dy < 0) _remainderY = 0;
            (_lastDx, _lastDy, _lastSide) = (dx, dy, side);
        }

        _previous = current;
        double extraX = dx * (gain - 1) + _remainderX;
        double extraY = dy * (gain - 1) + _remainderY;
        int x = (int)(_adaptive ? Math.Round(extraX) : Math.Truncate(extraX));
        int y = (int)(_adaptive ? Math.Round(extraY) : Math.Truncate(extraY));
        (_remainderX, _remainderY) = (extraX - x, extraY - y);
        if (x == 0 && y == 0) return;
        var desktop = platform.Desktop;
        var target = new Point(Math.Clamp(current.X + x, desktop.Left, desktop.Right - 1),
            Math.Clamp(current.Y + y, desktop.Top, desktop.Bottom - 1));
        if (target == current) return;

        // Recheck before each correction, including when MyTools starts midway through a glide.
        // Never feed our own movement, an external jump or a clipped position back into the gain.
        if (CheckOwner(nowMs) || (_adaptive && platform.ButtonDown) ||
            !platform.Read(out var latest) || latest != current ||
            !platform.Move(target) || !platform.Read(out var actual) || actual != target)
        {
            Reset();
            return;
        }
        _previous = actual;
    }
}

internal sealed class WindowsPointer : IPointerPlatform, IDisposable
{
    private readonly PrecisionTargets _targets = new();
    private Rectangle _display;
    private double _scale = 1;
    private long _refreshAt;

    internal static bool HasMarker(string name)
    {
        try
        {
            if (!EventWaitHandle.TryOpenExisting(name, out var marker)) return false;
            marker.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException) { return true; }
    }

    public bool MyToolsBoostActive => HasMarker(@"Local\MyTools_PointerBoost_v1");
    public bool ButtonDown => NativeMethods.GetAsyncKeyState(1) < 0 || NativeMethods.GetAsyncKeyState(2) < 0 ||
        NativeMethods.GetAsyncKeyState(4) < 0;
    public Rectangle Desktop => System.Windows.Forms.SystemInformation.VirtualScreen;
    public bool Read(out Point point)
    {
        bool ok = NativeMethods.GetCursorPos(out var p);
        point = new Point(p.X, p.Y);
        return ok;
    }
    public bool Move(Point point) => NativeMethods.SetCursorPos(point.X, point.Y);

    public (Rectangle, double) Display(Point point)
    {
        long now = Environment.TickCount64;
        if (!_display.Contains(point) || now >= _refreshAt)
        {
            _display = System.Windows.Forms.Screen.FromPoint(point).Bounds;
            var handle = MonitorFromPoint(new NativeMethods.POINT { X = point.X, Y = point.Y }, 2);
            _scale = handle != 0 && GetDpiForMonitor(handle, 0, out var dpi, out _) == 0 && dpi > 0
                ? dpi / 96.0 : 1.0;
            _refreshAt = now + 1000;
        }
        return (_display, _scale);
    }
    public Rectangle[] Nearby(Point point, double scale, Rectangle bounds, int dx, int dy) =>
        _targets.Nearby(point, scale, bounds, dx, dy);
    public void ClearTargets() => _targets.Reset();
    public void Dispose() => _targets.Dispose();

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(NativeMethods.POINT point, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);
}
