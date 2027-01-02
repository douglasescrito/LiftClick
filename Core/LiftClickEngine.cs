using Drawing = System.Drawing;

namespace LiftClick.Core;

public enum LiftActionKind
{
    None = 0,
    SingleClick = 1,
    DoubleClick = 2,
    StartDrag = 3,
    EndDrag = 4
}

public enum HoldVisualState
{
    Hidden = 0,
    HoldArmed = 1, // Pause 320..950 ms: lift = double-click, pull = drag
    Rested = 2,    // Pause > 950 ms: safe to lift without clicking
    Dragging = 3,  // Dragging / selecting text
    DragGrace = 4  // Brief clutch window (~380 ms) to resume drag
}

public readonly record struct ClickDecision(
    LiftActionKind Kind,
    int X = 0,
    int Y = 0)
{
    public bool ShouldClick => Kind == LiftActionKind.SingleClick;
    public static ClickDecision None => new(LiftActionKind.None);
    public static ClickDecision Single(int x, int y) => new(LiftActionKind.SingleClick, x, y);
    public static ClickDecision Double(int x, int y) => new(LiftActionKind.DoubleClick, x, y);
    public static ClickDecision BeginDrag(int x, int y) => new(LiftActionKind.StartDrag, x, y);
    public static ClickDecision FinishDrag() => new(LiftActionKind.EndDrag);
}

public readonly record struct HoldTiming(
    long ArmMs = LiftClickSettings.DefaultHoldArmMs,
    long CancelMs = LiftClickSettings.DefaultHoldCancelMs,
    long DragGraceMs = LiftClickSettings.DefaultDragGraceMs)
{
    public static HoldTiming Default => new(
        LiftClickSettings.DefaultHoldArmMs,
        LiftClickSettings.DefaultHoldCancelMs,
        LiftClickSettings.DefaultDragGraceMs);

    public static HoldTiming FromSettings(LiftClickSettings? settings) =>
        settings is null
            ? Default
            : new HoldTiming(settings.HoldArmMs, settings.HoldCancelMs, settings.DragGraceMs).Normalized();

    public HoldTiming Normalized()
    {
        long arm = Math.Clamp(ArmMs, LiftClickSettings.MinHoldArmMs, LiftClickSettings.MaxHoldArmMs);
        long cancel = Math.Clamp(CancelMs, LiftClickSettings.MinHoldCancelMs, LiftClickSettings.MaxHoldCancelMs);
        if (cancel < arm + LiftClickSettings.MinHoldWindowGapMs)
            cancel = Math.Min(LiftClickSettings.MaxHoldCancelMs, arm + LiftClickSettings.MinHoldWindowGapMs);
        long grace = Math.Clamp(DragGraceMs, LiftClickSettings.MinDragGraceMs, LiftClickSettings.MaxDragGraceMs);
        return new HoldTiming(arm, cancel, grace);
    }

    public long EffectiveArmMs(bool isResizeCursor) =>
        isResizeCursor ? Math.Min(LiftClickEngine.ResizeHoldArmMs, ArmMs) : ArmMs;
}

/// <summary>
/// Unified 1-finger Release-to-Click engine (0 ms simple click + pause-with-windows):
/// - Touch &amp; lift quickly (&lt; 320 ms still) -> instant Single Click (0 ms) at the live pointer.
/// - Hold still 320..950 ms (120 ms on resize borders) + lift -> Double Click (0 ms).
/// - Hold still 320..950 ms + pull (&gt; 4 px) -> Drag / Text Selection (no click before dragging; lift drops).
/// - Hold still &gt; 950 ms (rested) + lift -> Cancel (0 clicks); moving again cleanly returns to gliding.
/// </summary>
public sealed class LiftClickEngine
{
    public const long HoldArmMs = 320;
    public const long ResizeHoldArmMs = 120;
    public const long HoldCancelMs = 950;
    public const double StillRadiusPx = 4.0;
    public const long DragGraceMs = 380;
    public const double DragClutchSpeedPxPerMs = 0.35;

    private const long MultiFingerCooldownMs = 150;
    private const long ButtonCooldownMs = 100;
    private const double UnconfirmedTravelPx = 10.0;

    private readonly record struct Sample(long TimeMs, int X, int Y);

    private readonly Sample[] _history = new Sample[16];
    private int _histCount;
    private int _histHead;

    private bool _inSession;
    private Drawing.Point _startPos;
    private double _maxTravelPx;
    private bool _multiFinger;
    private bool _hadConfidentFinger;
    private bool _physicalButton;
    private long? _lastMultiFingerEndMs, _lastButtonMs;

    // 1-finger pause-with-windows state
    private long _stillSinceMs;
    private Drawing.Point _stillAnchor;
    private bool _holdArmed;
    private bool _holdRested;

    // Drag state (+ brief clutch grace if lifting while moving fast)
    private bool _isDragging;
    private bool _dragGraceActive;
    private long _dragGraceUntilMs;

    public HoldVisualState VisualState { get; private set; } = HoldVisualState.Hidden;
    public bool NeedsTimerTick => _inSession || _dragGraceActive;
    public bool IsDraggingOrGrace => _isDragging || _dragGraceActive;

    public ClickDecision CancelDrag()
    {
        if (!_isDragging && !_dragGraceActive) return ClickDecision.None;
        // Esc, a physical click or a failed press consumes this finger's lift.
        if (_inSession) _physicalButton = true;
        _isDragging = false;
        _dragGraceActive = false;
        _dragGraceUntilMs = 0;
        _holdArmed = false;
        _holdRested = false;
        VisualState = HoldVisualState.Hidden;
        return ClickDecision.FinishDrag();
    }

    /// <summary>
    /// Periodic timer tick (~16 ms) while a finger is down or in drag grace.
    /// Ensures pause windows arm/expire even when the touchpad stops emitting stationary HID frames.
    /// </summary>
    public ClickDecision Tick(long nowMs, Drawing.Point cursorPos, bool holdGesturesEnabled, bool isResizeCursor = false, HoldTiming? timing = null)
    {
        var t = (timing ?? HoldTiming.Default).Normalized();
        if (_dragGraceActive)
        {
            if (nowMs >= _dragGraceUntilMs)
            {
                _dragGraceActive = false;
                _dragGraceUntilMs = 0;
                VisualState = HoldVisualState.Hidden;
                return ClickDecision.FinishDrag();
            }
            VisualState = HoldVisualState.DragGrace;
            return ClickDecision.None;
        }

        if (!_inSession)
        {
            VisualState = HoldVisualState.Hidden;
            return ClickDecision.None;
        }

        if (_isDragging)
        {
            VisualState = HoldVisualState.Dragging;
            return ClickDecision.None;
        }

        if (!holdGesturesEnabled || _multiFinger || _physicalButton || !_hadConfidentFinger)
        {
            _holdArmed = false;
            _holdRested = false;
            VisualState = HoldVisualState.Hidden;
            return ClickDecision.None;
        }

        return EvaluateHoldState(nowMs, cursorPos, isResizeCursor, t);
    }

    public ClickDecision ProcessFrame(
        long nowMs,
        int activeFingers,
        bool anyConfidentFinger,
        bool physicalButtonDown,
        Drawing.Point cursorPos,
        bool holdGesturesEnabled = true,
        bool isResizeCursor = false,
        HoldTiming? timing = null)
    {
        var t = (timing ?? HoldTiming.Default).Normalized();
        if (physicalButtonDown)
        {
            _lastButtonMs = nowMs;
            _physicalButton = true;
            if (_isDragging || _dragGraceActive)
            {
                _inSession = activeFingers > 0;
                return CancelDrag();
            }
        }

        // Handle active drag-clutch grace window
        if (_dragGraceActive)
        {
            if (activeFingers == 1)
            {
                // Finger returned in time -> seamlessly resume dragging!
                _dragGraceActive = false;
                _dragGraceUntilMs = 0;
                _isDragging = true;
                _inSession = true;
                _multiFinger = false;
                _histCount = 0;
                _histHead = 0;
                AddSample(nowMs, cursorPos);
                VisualState = HoldVisualState.Dragging;
                return ClickDecision.None;
            }
            if (activeFingers > 1 || nowMs >= _dragGraceUntilMs)
            {
                _dragGraceActive = false;
                _dragGraceUntilMs = 0;
                VisualState = HoldVisualState.Hidden;
                if (activeFingers > 1)
                {
                    _inSession = true;
                    _multiFinger = true;
                }
                return ClickDecision.FinishDrag();
            }
            VisualState = HoldVisualState.DragGrace;
            return ClickDecision.None;
        }

        // Handle active drag
        if (_isDragging)
        {
            if (activeFingers == 1)
            {
                AddSample(nowMs, cursorPos);
                VisualState = HoldVisualState.Dragging;
                return ClickDecision.None;
            }

            if (activeFingers > 1)
            {
                _isDragging = false;
                _multiFinger = true;
                VisualState = HoldVisualState.Hidden;
                return ClickDecision.FinishDrag();
            }

            // All fingers lifted during drag
            AddSample(nowMs, cursorPos);
            _inSession = false;
            _isDragging = false;

            double liftSpeed = ComputeRecentSpeed(nowMs, 55);
            if (t.DragGraceMs > 0 && liftSpeed > DragClutchSpeedPxPerMs)
            {
                // Lifted while moving quickly -> keep dragging briefly so user can clutch across screen
                _dragGraceActive = true;
                _dragGraceUntilMs = nowMs + t.DragGraceMs;
                VisualState = HoldVisualState.DragGrace;
                return ClickDecision.None;
            }

            // Stopped and lifted -> drop immediately (0 ms)
            VisualState = HoldVisualState.Hidden;
            return ClickDecision.FinishDrag();
        }

        // === FINGER(S) ON TOUCHPAD ===
        if (activeFingers > 0)
        {
            if (!_inSession)
            {
                _inSession = true;
                _startPos = cursorPos;
                _maxTravelPx = 0;
                _multiFinger = activeFingers > 1;
                _hadConfidentFinger = anyConfidentFinger;
                _physicalButton = physicalButtonDown;
                _stillSinceMs = nowMs;
                _stillAnchor = cursorPos;
                _holdArmed = false;
                _holdRested = false;
                _histCount = 0;
                _histHead = 0;
            }
            else if (anyConfidentFinger)
            {
                _hadConfidentFinger = true;
            }

            if (activeFingers > 1)
            {
                _multiFinger = true;
                _holdArmed = false;
                _holdRested = false;
                VisualState = HoldVisualState.Hidden;
            }

            double travel = Distance(_startPos, cursorPos);
            if (travel > _maxTravelPx) _maxTravelPx = travel;

            if (!holdGesturesEnabled || _multiFinger || _physicalButton || !_hadConfidentFinger)
            {
                VisualState = HoldVisualState.Hidden;
                return ClickDecision.None;
            }

            return EvaluateHoldState(nowMs, cursorPos, isResizeCursor, t);
        }

        // === ALL FINGERS LIFTED ===
        if (!_inSession)
        {
            VisualState = HoldVisualState.Hidden;
            return ClickDecision.None;
        }
        _inSession = false;
        _maxTravelPx = Math.Max(_maxTravelPx, Distance(_startPos, cursorPos));

        // Re-evaluate hold window at exact lift timestamp in case timer tick hadn't run yet
        if (holdGesturesEnabled && !_multiFinger && !_physicalButton && _hadConfidentFinger)
        {
            long stillMsAtLift = Math.Max(0, nowMs - _stillSinceMs);
            long armMs = t.EffectiveArmMs(isResizeCursor);
            if (stillMsAtLift > t.CancelMs)
            {
                _holdRested = true;
                _holdArmed = false;
            }
            else if (stillMsAtLift >= armMs && Distance(_stillAnchor, cursorPos) <= StillRadiusPx)
            {
                _holdArmed = true;
                _holdRested = false;
            }
        }

        bool wasArmed = _holdArmed;
        bool wasRested = _holdRested;
        _holdArmed = false;
        _holdRested = false;
        VisualState = HoldVisualState.Hidden;

        if (_multiFinger)
        {
            _lastMultiFingerEndMs = nowMs;
            return ClickDecision.None;
        }

        if (_lastMultiFingerEndMs is long lastMulti && nowMs - lastMulti < MultiFingerCooldownMs)
            return ClickDecision.None;

        if (_physicalButton || (_lastButtonMs is long lastButton && nowMs - lastButton < ButtonCooldownMs))
            return ClickDecision.None;

        if (!_hadConfidentFinger && _maxTravelPx < UnconfirmedTravelPx)
            return ClickDecision.None;

        if (holdGesturesEnabled)
        {
            if (wasRested)
            {
                // Rested > 950 ms -> safe cancel, 0 clicks!
                return ClickDecision.None;
            }

            if (wasArmed)
            {
                // Held 320..950 ms and lifted without pulling -> Double Click!
                return ClickDecision.Double(cursorPos.X, cursorPos.Y);
            }
        }

        // MyTools Lightning: never rewind to a historical sample or to an earlier tap.
        return ClickDecision.Single(cursorPos.X, cursorPos.Y);
    }

    private ClickDecision EvaluateHoldState(long nowMs, Drawing.Point cursorPos, bool isResizeCursor, HoldTiming t)
    {
        double distFromAnchor = Distance(_stillAnchor, cursorPos);
        long armMs = t.EffectiveArmMs(isResizeCursor);

        if (distFromAnchor > StillRadiusPx)
        {
            // Finger pulled out of still anchor!
            if (_holdArmed && !_holdRested)
            {
                // Pulled during the Armed window -> Start Drag at exact anchor (no prior click!)
                _holdArmed = false;
                _holdRested = false;
                _isDragging = true;
                _histCount = 0;
                _histHead = 0;
                AddSample(nowMs, cursorPos);
                VisualState = HoldVisualState.Dragging;
                return ClickDecision.BeginDrag(_stillAnchor.X, _stillAnchor.Y);
            }

            // Otherwise (normal gliding, OR moving away after resting > CancelMs): reset cleanly to gliding
            _stillAnchor = cursorPos;
            _stillSinceMs = nowMs;
            _holdArmed = false;
            _holdRested = false;
            VisualState = HoldVisualState.Hidden;
            return ClickDecision.None;
        }

        long stillMs = Math.Max(0, nowMs - _stillSinceMs);
        if (stillMs > t.CancelMs)
        {
            _holdArmed = false;
            _holdRested = true;
            VisualState = HoldVisualState.Rested;
        }
        else if (stillMs >= armMs)
        {
            _holdArmed = true;
            _holdRested = false;
            VisualState = HoldVisualState.HoldArmed;
        }
        else
        {
            _holdArmed = false;
            _holdRested = false;
            VisualState = HoldVisualState.Hidden;
        }

        return ClickDecision.None;
    }

    private void AddSample(long timeMs, Drawing.Point pt)
    {
        _history[_histHead] = new Sample(timeMs, pt.X, pt.Y);
        _histHead = (_histHead + 1) % _history.Length;
        if (_histCount < _history.Length) _histCount++;
    }

    private double ComputeRecentSpeed(long nowMs, long windowMs)
    {
        if (_histCount < 2) return 0;
        int latestIdx = (_histHead - 1 + _history.Length) % _history.Length;
        Sample latest = _history[latestIdx];
        Sample oldest = latest;

        for (int i = 1; i < _histCount; i++)
        {
            int idx = (_histHead - 1 - i + _history.Length) % _history.Length;
            Sample s = _history[idx];
            if (nowMs - s.TimeMs > windowMs * 2 && i > 1) break;
            if (nowMs - s.TimeMs > windowMs) break;
            oldest = s;
        }

        long dt = Math.Max(1, latest.TimeMs - oldest.TimeMs);
        double dx = latest.X - oldest.X;
        double dy = latest.Y - oldest.Y;
        return Math.Sqrt(dx * dx + dy * dy) / dt;
    }

    private static double Distance(Drawing.Point a, Drawing.Point b)
    {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
