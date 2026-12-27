using Drawing = System.Drawing;

namespace LiftClick.Core;

public readonly record struct ClickDecision(bool ShouldClick, int X = 0, int Y = 0);

/// <summary>
/// Ultra-fast 0 ms Release-to-Click engine (MyTools Lightning / DirectRaw behavior):
/// - Touch and lift with 1 finger -> instant left click (even on stationary quick taps).
/// - Pre-lift anchor compensation when the finger moved >= 3 px.
/// - 100 ms cooldown after multi-finger gestures + palm brush guard.
/// </summary>
public sealed class LiftClickEngine
{
    private const long MultiFingerCooldownMs = 100;
    private const long PalmMinDurationMs = 60;
    private const double PalmMaxTravelPx = 6.0;
    private const double AnchorCompensationMinTravelPx = 3.0;

    private readonly record struct Sample(long TimeMs, int X, int Y);

    private readonly Sample[] _history = new Sample[16];
    private int _histCount;
    private int _histHead;

    private bool _inSession;
    private long _sessionStartMs;
    private Drawing.Point _startPos;
    private double _maxTravelPx;
    private bool _multiFinger;
    private bool _hadConfidentFinger;
    private bool _physicalButton;
    private long _lastMultiFingerEndMs;

    public ClickDecision ProcessFrame(
        long nowMs,
        int activeFingers,
        bool anyConfidentFinger,
        bool physicalButtonDown,
        Drawing.Point cursorPos)
    {
        if (physicalButtonDown) _physicalButton = true;

        if (activeFingers > 0)
        {
            if (!_inSession)
            {
                _inSession = true;
                _sessionStartMs = nowMs;
                _startPos = cursorPos;
                _maxTravelPx = 0;
                _multiFinger = activeFingers > 1;
                _hadConfidentFinger = anyConfidentFinger;
                _physicalButton = physicalButtonDown;
                _histCount = 0;
                _histHead = 0;
            }
            else if (anyConfidentFinger)
            {
                _hadConfidentFinger = true;
            }

            if (activeFingers > 1) _multiFinger = true;

            double travel = Distance(_startPos, cursorPos);
            if (travel > _maxTravelPx) _maxTravelPx = travel;

            AddSample(nowMs, cursorPos);
            return default;
        }

        // All fingers lifted
        if (!_inSession) return default;
        _inSession = false;

        if (_multiFinger)
        {
            _lastMultiFingerEndMs = nowMs;
            return default;
        }

        if (_lastMultiFingerEndMs > 0 && (nowMs - _lastMultiFingerEndMs) < MultiFingerCooldownMs)
            return default;

        if (_physicalButton) return default;

        long sessionDurationMs = Math.Max(0, nowMs - _sessionStartMs);
        if (!_hadConfidentFinger && sessionDurationMs > PalmMinDurationMs && _maxTravelPx < PalmMaxTravelPx)
            return default;

        // Compensate for micro finger-roll drift only when the finger actually glided
        Drawing.Point anchor = _maxTravelPx >= AnchorCompensationMinTravelPx
            ? GetStablePoint(nowMs, cursorPos)
            : cursorPos;
        return new ClickDecision(true, anchor.X, anchor.Y);
    }

    private void AddSample(long timeMs, Drawing.Point pt)
    {
        _history[_histHead] = new Sample(timeMs, pt.X, pt.Y);
        _histHead = (_histHead + 1) % _history.Length;
        if (_histCount < _history.Length) _histCount++;
    }

    private Drawing.Point GetStablePoint(long nowMs, Drawing.Point fallback)
    {
        if (_histCount < 2) return fallback;
        for (int i = 1; i < _histCount; i++)
        {
            int idx = (_histHead - 1 - i + _history.Length) % _history.Length;
            Sample s = _history[idx];
            long age = nowMs - s.TimeMs;
            if (age >= 25 && age <= 60)
            {
                var pt = new Drawing.Point(s.X, s.Y);
                if (Distance(pt, fallback) <= 16.0) return pt;
            }
            if (age > 60) break;
        }
        return fallback;
    }

    private static double Distance(Drawing.Point a, Drawing.Point b)
    {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
