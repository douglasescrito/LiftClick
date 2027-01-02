using System.Drawing;
using LiftClick.Core;
using Xunit;

namespace LiftClick.Tests;

public sealed class LiftClickEngineTests
{
    [Fact]
    public void StationaryQuickTap_ClicksImmediatelyAtExactCursorPosition()
    {
        var engine = new LiftClickEngine();
        var pt = new Point(400, 300);

        Assert.Equal(LiftActionKind.None, engine.ProcessFrame(100, 1, true, false, pt).Kind);
        var decision = engine.ProcessFrame(140, 0, false, false, pt);

        Assert.True(decision.ShouldClick);
        Assert.Equal(400, decision.X);
        Assert.Equal(300, decision.Y);
    }

    [Fact]
    public void GlideAndLift_ClickStaysAtTheReleasePoint()
    {
        var engine = new LiftClickEngine();

        engine.ProcessFrame(100, 1, true, false, new Point(100, 100));
        engine.ProcessFrame(150, 1, true, false, new Point(200, 200));
        engine.ProcessFrame(180, 1, true, false, new Point(200, 200)); // Stable target ~40 ms before lift
        engine.ProcessFrame(210, 1, true, false, new Point(206, 205)); // Finger roll during lift-off

        var decision = engine.ProcessFrame(220, 0, false, false, new Point(208, 206));

        Assert.True(decision.ShouldClick);
        Assert.Equal(208, decision.X);
        Assert.Equal(206, decision.Y);
    }

    [Fact]
    public void RapidDoubleTap_EachClickUsesItsOwnReleasePoint()
    {
        var engine = new LiftClickEngine();

        engine.ProcessFrame(100, 1, true, false, new Point(320, 180));
        var first = engine.ProcessFrame(130, 0, false, false, new Point(320, 180));

        // A quick second tap may intentionally land on a neighbouring control.
        engine.ProcessFrame(200, 1, true, false, new Point(329, 186));
        var second = engine.ProcessFrame(230, 0, false, false, new Point(329, 186));

        Assert.Equal(LiftActionKind.SingleClick, first.Kind);
        Assert.Equal(320, first.X);
        Assert.Equal(180, first.Y);

        Assert.Equal(LiftActionKind.SingleClick, second.Kind);
        Assert.Equal(329, second.X);
        Assert.Equal(186, second.Y);
    }

    [Fact]
    public void HoldThenLiftInWindow_FiresDoubleClickAtRelease()
    {
        var engine = new LiftClickEngine();
        var pt = new Point(500, 400);

        engine.ProcessFrame(100, 1, true, false, pt);
        engine.Tick(450, pt, holdGesturesEnabled: true); // 350 ms still -> HoldArmed
        Assert.Equal(HoldVisualState.HoldArmed, engine.VisualState);

        var decision = engine.ProcessFrame(500, 0, false, false, new Point(501, 400));
        Assert.Equal(LiftActionKind.DoubleClick, decision.Kind);
        Assert.Equal(501, decision.X);
        Assert.Equal(400, decision.Y);
    }

    [Fact]
    public void HoldThenPull_StartsDragWithoutPriorClick_AndDropsAt0msWhenStopped()
    {
        var engine = new LiftClickEngine();
        var anchor = new Point(150, 200);

        engine.ProcessFrame(100, 1, true, false, anchor);
        Assert.Equal(LiftActionKind.None, engine.Tick(460, anchor, holdGesturesEnabled: true).Kind);
        Assert.Equal(HoldVisualState.HoldArmed, engine.VisualState);

        // Pulling > 4 px while HoldArmed starts drag at exact anchor (never clicks before dragging!)
        var start = engine.ProcessFrame(490, 1, true, false, new Point(160, 200));
        Assert.Equal(LiftActionKind.StartDrag, start.Kind);
        Assert.Equal(150, start.X);
        Assert.Equal(200, start.Y);
        Assert.Equal(HoldVisualState.Dragging, engine.VisualState);

        // Glide while dragging, pause briefly, then lift -> immediate EndDrag
        engine.ProcessFrame(540, 1, true, false, new Point(300, 200));
        engine.ProcessFrame(620, 1, true, false, new Point(300, 200));
        var end = engine.ProcessFrame(640, 0, false, false, new Point(300, 200));
        Assert.Equal(LiftActionKind.EndDrag, end.Kind);
        Assert.Equal(HoldVisualState.Hidden, engine.VisualState);
    }

    [Fact]
    public void HoldPastCancelWindow_RestsAndCancelsClick_AndMovingResetsToGliding()
    {
        var engine = new LiftClickEngine();
        var pt = new Point(600, 300);

        engine.ProcessFrame(100, 1, true, false, pt);
        engine.Tick(1100, pt, holdGesturesEnabled: true); // 1000 ms still > 950 ms -> Rested
        Assert.Equal(HoldVisualState.Rested, engine.VisualState);

        // Lifting while rested produces 0 clicks
        Assert.Equal(LiftActionKind.None, engine.ProcessFrame(1150, 0, false, false, pt).Kind);

        // Moving away after resting must NOT start drag; it resumes normal gliding
        engine.ProcessFrame(2000, 1, true, false, pt);
        engine.Tick(3000, pt, holdGesturesEnabled: true);
        Assert.Equal(HoldVisualState.Rested, engine.VisualState);
        var moveAfterRest = engine.ProcessFrame(3050, 1, true, false, new Point(625, 300));
        Assert.Equal(LiftActionKind.None, moveAfterRest.Kind);
        Assert.Equal(HoldVisualState.Hidden, engine.VisualState);
    }

    [Fact]
    public void ResizeCursor_ArmsDragFasterAt120ms()
    {
        var engine = new LiftClickEngine();
        var edge = new Point(800, 400);

        engine.ProcessFrame(100, 1, true, false, edge, holdGesturesEnabled: true, isResizeCursor: true);
        engine.Tick(230, edge, holdGesturesEnabled: true, isResizeCursor: true); // 130 ms >= 120 ms
        Assert.Equal(HoldVisualState.HoldArmed, engine.VisualState);

        var start = engine.ProcessFrame(250, 1, true, false, new Point(810, 400), holdGesturesEnabled: true, isResizeCursor: true);
        Assert.Equal(LiftActionKind.StartDrag, start.Kind);
    }

    [Fact]
    public void DragClutch_FastLiftEntersGrace_RetouchResumes_TimeoutDrops()
    {
        var engine = new LiftClickEngine();
        var startPt = new Point(100, 100);

        engine.ProcessFrame(100, 1, true, false, startPt);
        engine.Tick(460, startPt, holdGesturesEnabled: true);
        Assert.Equal(LiftActionKind.StartDrag, engine.ProcessFrame(480, 1, true, false, new Point(112, 100)).Kind);

        // Move quickly and lift -> enters DragGrace instead of dropping immediately
        engine.ProcessFrame(500, 1, true, false, new Point(140, 100));
        var fastLift = engine.ProcessFrame(520, 0, false, false, new Point(170, 100)); // ~1.45 px/ms > 0.35
        Assert.Equal(LiftActionKind.None, fastLift.Kind);
        Assert.Equal(HoldVisualState.DragGrace, engine.VisualState);

        // Re-touch 1 finger within 380 ms -> resumes drag seamlessly
        var resume = engine.ProcessFrame(700, 1, true, false, new Point(175, 100));
        Assert.Equal(LiftActionKind.None, resume.Kind);
        Assert.Equal(HoldVisualState.Dragging, engine.VisualState);

        // Fast lift again, then timeout -> EndDrag
        engine.ProcessFrame(720, 1, true, false, new Point(210, 100));
        engine.ProcessFrame(740, 0, false, false, new Point(240, 100));
        Assert.Equal(HoldVisualState.DragGrace, engine.VisualState);
        Assert.Equal(LiftActionKind.EndDrag, engine.Tick(1130, new Point(240, 100), holdGesturesEnabled: true).Kind);
    }

    [Fact]
    public void HoldGesturesDisabled_AlwaysFiresSingleClickOnLift()
    {
        var engine = new LiftClickEngine();
        var pt = new Point(300, 300);

        engine.ProcessFrame(100, 1, true, false, pt, holdGesturesEnabled: false);
        engine.Tick(600, pt, holdGesturesEnabled: false);
        Assert.Equal(HoldVisualState.Hidden, engine.VisualState);

        var decision = engine.ProcessFrame(620, 0, false, false, pt, holdGesturesEnabled: false);
        Assert.Equal(LiftActionKind.SingleClick, decision.Kind);
    }

    [Fact]
    public void MultiFingerGesture_NeverClicksAndEnforces150msCooldown()
    {
        var engine = new LiftClickEngine();

        engine.ProcessFrame(100, 2, true, false, new Point(500, 500));
        engine.ProcessFrame(150, 1, true, false, new Point(500, 500));
        var afterMulti = engine.ProcessFrame(170, 0, false, false, new Point(500, 500));
        Assert.Equal(LiftActionKind.None, afterMulti.Kind);

        engine.ProcessFrame(200, 1, true, false, new Point(500, 500));
        var trailingBounce = engine.ProcessFrame(220, 0, false, false, new Point(500, 500));
        Assert.Equal(LiftActionKind.None, trailingBounce.Kind);

        engine.ProcessFrame(280, 1, true, false, new Point(510, 510));
        Assert.Equal(LiftActionKind.None, engine.ProcessFrame(319, 0, false, false, new Point(510, 510)).Kind);
        engine.ProcessFrame(320, 1, true, false, new Point(510, 510));
        var normalClick = engine.ProcessFrame(321, 0, false, false, new Point(510, 510));
        Assert.Equal(LiftActionKind.SingleClick, normalClick.Kind);
    }

    [Fact]
    public void ConfidenceGuardIncludesTheFinalMovement()
    {
        var engine = new LiftClickEngine();
        engine.ProcessFrame(100, 1, false, false, new Point(90, 200));
        Assert.Equal(LiftActionKind.None, engine.ProcessFrame(130, 0, false, false, new Point(99, 200)).Kind);
        engine.ProcessFrame(300, 1, false, false, new Point(90, 200));
        Assert.Equal(ClickDecision.Single(100, 200), engine.ProcessFrame(400, 0, false, false, new Point(100, 200)));
    }

    [Fact]
    public void PhysicalButtonDoesNotEchoOnTheNextLift()
    {
        var engine = new LiftClickEngine();
        var point = new Point(90, 50);
        engine.ProcessFrame(100, 1, true, true, point);
        Assert.Equal(ClickDecision.None, engine.ProcessFrame(120, 0, false, false, point));
        engine.ProcessFrame(150, 1, true, false, point);
        Assert.Equal(ClickDecision.None, engine.ProcessFrame(199, 0, false, false, point));
        engine.ProcessFrame(200, 1, true, false, point);
        Assert.Equal(ClickDecision.Single(90, 50), engine.ProcessFrame(230, 0, false, false, point));
    }

    [Fact]
    public void PhysicalButtonClick_SuppressesLiftClick()
    {
        var engine = new LiftClickEngine();

        engine.ProcessFrame(100, 1, true, false, new Point(250, 250));
        engine.ProcessFrame(130, 1, true, true, new Point(250, 250));
        var decision = engine.ProcessFrame(180, 0, false, false, new Point(250, 250));

        Assert.Equal(LiftActionKind.None, decision.Kind);
    }

    [Fact]
    public void PalmBrushGuard_IgnoresLongUnconfidentStationaryTouch_AllowsNormalTouches()
    {
        var engine = new LiftClickEngine();

        engine.ProcessFrame(100, 1, false, false, new Point(300, 300));
        engine.ProcessFrame(180, 1, false, false, new Point(302, 301));
        var palm = engine.ProcessFrame(200, 0, false, false, new Point(302, 301));
        Assert.Equal(LiftActionKind.None, palm.Kind);

        engine.ProcessFrame(400, 1, true, false, new Point(300, 300));
        var finger = engine.ProcessFrame(500, 0, false, false, new Point(302, 301));
        Assert.Equal(LiftActionKind.SingleClick, finger.Kind);
    }
}
