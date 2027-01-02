using System.Drawing;

namespace LiftClick.Core;

/// <summary>Scales a single movement along its original direction, without steering the pointer.</summary>
internal sealed class AdaptivePointer
{
    private double _lastMs = double.NaN, _speed, _peak;
    private Rectangle _display;
    private double _scale;

    public void Reset()
    {
        _lastMs = double.NaN;
        _speed = _peak = 0;
    }

    private static double Ramp(double value, double low, double high)
    {
        double t = Math.Clamp((value - low) / (high - low), 0, 1);
        return t * t * (3 - 2 * t);
    }

    // Use the position reported by Windows before applying this step's extra movement.
    // The caller supplies a snapshot of visible, actionable controls in physical pixels.
    public double Gain(Point point, int dx, int dy, double nowMs, double scale, double maximum,
        Rectangle[] targets, Rectangle monitor)
    {
        if (maximum <= 1 || !double.IsFinite(maximum) || scale <= 0 || !double.IsFinite(scale))
        {
            Reset();
            return 1;
        }
        if (dx == 0 && dy == 0) return 1;

        double elapsed = nowMs - _lastMs;
        bool first = !(elapsed > 0 && elapsed <= 80) || monitor != _display || scale != _scale;
        (_lastMs, _scale, _display) = (nowMs, scale, monitor);
        double dt = first ? 8 : Math.Clamp(elapsed, 1, 32);
        double length = Math.Sqrt((double)dx * dx + (double)dy * dy);
        double speed = length / (dt * scale); // logical pixels per millisecond

        // Smooth brief slow samples during travel. Let acceleration take effect immediately.
        _speed = first || speed >= _speed ? speed : speed + (_speed - speed) * Math.Exp(-dt / 5);
        _peak = first ? speed : Math.Max(speed, _peak * Math.Exp(-dt / 80));
        double freeGain = 1 + (maximum - 1) * Ramp(_speed, .25, .78);
        if (_speed >= .78 || targets.Length == 0) return freeGain;

        // A fine adjustment can start right on a target. At medium speeds, look for deceleration.
        double fine = 1 - Ramp(_speed, .25, .47);
        double braking = Ramp(_peak - _speed, .06, .32) * (1 - Ramp(_speed, .32, .75));
        double intent = Math.Max(fine, braking);
        if (intent <= 0) return freeGain;

        double best = 0;
        foreach (var bounds in targets)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0 ||
                bounds.Width > 72 * scale || bounds.Height > 48 * scale) continue;
            int centerX = bounds.Left + (bounds.Width - 1) / 2;
            int centerY = bounds.Top + (bounds.Height - 1) / 2;
            if (!monitor.Contains(centerX, centerY)) continue;

            // Inside the control, allow fine corrections in any direction.
            if (bounds.Contains(point))
            {
                best = 1;
                break;
            }

            // Outside, slow down only on approach. Ignore lateral motion and departures.
            double x = (double)centerX - point.X, y = (double)centerY - point.Y;
            double edgeX = Math.Max(0, Math.Abs(x) - bounds.Width / 2.0);
            double edgeY = Math.Max(0, Math.Abs(y) - bounds.Height / 2.0);
            if (edgeX >= 16 * scale || edgeY >= 16 * scale) continue;
            double distance = Math.Sqrt(edgeX * edgeX + edgeY * edgeY);
            double alignment = (x * dx + y * dy) / (length * Math.Sqrt(x * x + y * y));
            double score = Ramp(alignment, .52, .94) * (1 - Ramp(distance / scale, 0, 16));
            best = Math.Max(best, score);
        }

        return freeGain + (.8 - freeGain) * intent * best;
    }
}
