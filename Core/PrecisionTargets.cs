using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace LiftClick.Core;

/// <summary>
/// Samples the control under the pointer and one just ahead of it. The input thread
/// only uses fresh, published rectangles. It never waits for an accessibility provider.
/// </summary>
internal sealed class PrecisionTargets : IDisposable
{
    private const int LifetimeMs = 120;
    private const int IntervalMs = 32;
    private readonly record struct Probe(Point Point, Point Ahead, nint Window, Rectangle Monitor,
        double Scale, int Generation, long Started);
    private sealed record Sample(Probe Request, Rectangle[] Bounds);

    private volatile Sample? _latest;
    private volatile bool _disposed;
    private int _generation, _busy;
    private long _nextRead;
    private nint _window;
    private Rectangle _monitor;
    private double _scale;

    internal Rectangle[] Nearby(Point point, double scale, Rectangle monitor, int dx, int dy)
    {
        if (_disposed) return [];
        if (!monitor.Contains(point) || !double.IsFinite(scale) || scale <= 0)
        {
            Reset();
            return [];
        }

        nint window = RootAt(point);
        if (window != _window || monitor != _monitor || scale != _scale)
        {
            Reset();
            (_window, _monitor, _scale) = (window, monitor, scale);
        }
        if (window == 0) return [];

        long now = Environment.TickCount64;
        if ((dx != 0 || dy != 0) && now >= Volatile.Read(ref _nextRead) &&
            Interlocked.CompareExchange(ref _busy, 1, 0) == 0)
        {
            double reach = 16 * scale / Math.Sqrt((double)dx * dx + (double)dy * dy);
            var ahead = new Point(point.X + (int)Math.Round(dx * reach), point.Y + (int)Math.Round(dy * reach));
            var probe = new Probe(point, ahead, window, monitor, scale, Volatile.Read(ref _generation), now);
            // At most one MTA work item, even if an application stops responding.
            if (!ThreadPool.UnsafeQueueUserWorkItem(static item => item.Owner.Read(item.Probe),
                    (Owner: this, Probe: probe), preferLocal: false))
                Volatile.Write(ref _busy, 0);
        }

        var sample = _latest;
        if (sample is null || !Current(sample.Request) || sample.Request.Window != window) return [];
        foreach (var bounds in sample.Bounds)
        {
            var center = new Point(bounds.X + (bounds.Width - 1) / 2, bounds.Y + (bounds.Height - 1) / 2);
            if (RootAt(center) != window) return [];
        }
        return sample.Bounds;
    }

    private bool Current(Probe request) => !_disposed && request.Generation == Volatile.Read(ref _generation)
        && Environment.TickCount64 - request.Started <= LifetimeMs;

    private void Read(Probe request)
    {
        int delay = IntervalMs;
        try
        {
            if (!Current(request) || Thread.CurrentThread.GetApartmentState() != ApartmentState.MTA) return;
            // Text and icons sometimes hide their clickable parent in a point query.
            // Keep a live reference only in this work item to walk up from the child.
            var cache = new CacheRequest { AutomationElementMode = AutomationElementMode.Full, TreeScope = TreeScope.Element };
            cache.Add(AutomationElement.ControlTypeProperty);
            cache.Add(AutomationElement.BoundingRectangleProperty);
            cache.Add(AutomationElement.IsEnabledProperty);
            cache.Add(AutomationElement.IsOffscreenProperty);
            cache.Add(AutomationElement.IsInvokePatternAvailableProperty);
            using var active = cache.Activate();
            var here = TargetAt(request, request.Point, cache);
            var ahead = here.Contains(request.Ahead) || !Current(request)
                ? Rectangle.Empty : TargetAt(request, request.Ahead, cache);
            if (Current(request))
            {
                Rectangle[] bounds = (here.IsEmpty, ahead.IsEmpty || here == ahead) switch
                {
                    (true, true) => [],
                    (true, false) => [ahead],
                    (false, true) => [here],
                    _ => [here, ahead]
                };
                _latest = new Sample(request, bounds);
            }
        }
        catch (Exception)
        {
            // The element may have closed, or the provider may be unavailable.
            // Continue using hand speed alone until the next successful sample.
            _latest = null;
            delay = 400;
        }
        finally
        {
            long now = Environment.TickCount64;
            if (now - request.Started > LifetimeMs) delay = 1000;
            Volatile.Write(ref _nextRead, now + delay);
            Volatile.Write(ref _busy, 0);
        }
    }

    private Rectangle TargetAt(Probe request, Point point, CacheRequest cache)
    {
        if (!request.Monitor.Contains(point) || RootAt(point) != request.Window) return default;
        var element = AutomationElement.FromPoint(new System.Windows.Point(point.X, point.Y));
        for (int level = 0; level < 4 && element != null && Current(request); level++)
        {
            var data = element.Cached;
            if (!data.IsEnabled || data.IsOffscreen) break;
            var rect = data.BoundingRectangle;
            if (!rect.Contains(point.X, point.Y) || rect.Width < 1 || rect.Height < 1 ||
                rect.Width > 72 * request.Scale || rect.Height > 48 * request.Scale)
                break;
            var type = data.ControlType;
            if (type == ControlType.Button || type == ControlType.SplitButton || type == ControlType.CheckBox ||
                type == ControlType.RadioButton || type == ControlType.Hyperlink || type == ControlType.MenuItem ||
                type == ControlType.TabItem || ((type == ControlType.Image || type == ControlType.Custom) &&
                    element.GetCachedPropertyValue(AutomationElement.IsInvokePatternAvailableProperty) is true))
            {
                var bounds = Rectangle.FromLTRB((int)Math.Floor(rect.Left), (int)Math.Floor(rect.Top),
                    (int)Math.Ceiling(rect.Right), (int)Math.Ceiling(rect.Bottom));
                return request.Monitor.Contains(bounds) && RootAt(point) == request.Window ? bounds : default;
            }
            if (level == 3 || type == ControlType.Window || type == ControlType.Edit) break;
            element = TreeWalker.ControlViewWalker.GetParent(element, cache);
        }
        return default;
    }

    internal void Reset()
    {
        Interlocked.Increment(ref _generation);
        _latest = null;
    }

    public void Dispose()
    {
        _disposed = true;
        Reset();
    }

    private static nint RootAt(Point point) =>
        GetAncestor(NativeMethods.WindowFromPhysicalPoint(new NativeMethods.POINT { X = point.X, Y = point.Y }), 2 /* GA_ROOT */);

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint flags);
}
