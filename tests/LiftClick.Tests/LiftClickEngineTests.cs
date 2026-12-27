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

        Assert.False(engine.ProcessFrame(100, 1, true, false, pt).ShouldClick);
        var decision = engine.ProcessFrame(140, 0, false, false, pt);

        Assert.True(decision.ShouldClick);
        Assert.Equal(400, decision.X);
        Assert.Equal(300, decision.Y);
    }

    [Fact]
    public void GlideAndLift_CompensatesMicroLiftOffDrift()
    {
        var engine = new LiftClickEngine();

        engine.ProcessFrame(100, 1, true, false, new Point(100, 100));
        engine.ProcessFrame(150, 1, true, false, new Point(200, 200));
        engine.ProcessFrame(180, 1, true, false, new Point(200, 200)); // Stable target ~40 ms before lift
        engine.ProcessFrame(210, 1, true, false, new Point(206, 205)); // Finger roll during lift-off

        var decision = engine.ProcessFrame(220, 0, false, false, new Point(208, 206));

        Assert.True(decision.ShouldClick);
        Assert.Equal(200, decision.X);
        Assert.Equal(200, decision.Y);
    }

    [Fact]
    public void RapidDoubleTap_FiresTwoDistinctClicks()
    {
        var engine = new LiftClickEngine();
        var pt = new Point(320, 180);

        engine.ProcessFrame(100, 1, true, false, pt);
        var first = engine.ProcessFrame(130, 0, false, false, pt);

        engine.ProcessFrame(200, 1, true, false, pt);
        var second = engine.ProcessFrame(230, 0, false, false, pt);

        Assert.True(first.ShouldClick);
        Assert.True(second.ShouldClick);
    }

    [Fact]
    public void MultiFingerGesture_NeverClicksAndEnforces100msCooldown()
    {
        var engine = new LiftClickEngine();

        // 2-finger scroll
        engine.ProcessFrame(100, 2, true, false, new Point(500, 500));
        engine.ProcessFrame(150, 1, true, false, new Point(500, 500)); // One finger lifts slightly earlier
        var afterMulti = engine.ProcessFrame(170, 0, false, false, new Point(500, 500));
        Assert.False(afterMulti.ShouldClick);

        // Trailing single-finger bounce 50 ms later (< 100 ms cooldown) must be ignored
        engine.ProcessFrame(200, 1, true, false, new Point(500, 500));
        var trailingBounce = engine.ProcessFrame(220, 0, false, false, new Point(500, 500));
        Assert.False(trailingBounce.ShouldClick);

        // Fresh tap after >= 100 ms cooldown fires normally
        engine.ProcessFrame(280, 1, true, false, new Point(510, 510));
        var normalClick = engine.ProcessFrame(310, 0, false, false, new Point(510, 510));
        Assert.True(normalClick.ShouldClick);
    }

    [Fact]
    public void PhysicalButtonClick_SuppressesLiftClick()
    {
        var engine = new LiftClickEngine();

        engine.ProcessFrame(100, 1, true, false, new Point(250, 250));
        engine.ProcessFrame(130, 1, true, true, new Point(250, 250));
        var decision = engine.ProcessFrame(180, 0, false, false, new Point(250, 250));

        Assert.False(decision.ShouldClick);
    }

    [Fact]
    public void PalmBrushGuard_IgnoresLongUnconfidentStationaryTouch_AllowsNormalTouches()
    {
        var engine = new LiftClickEngine();

        // Palm resting > 60 ms with < 6 px travel and no confidence
        engine.ProcessFrame(100, 1, false, false, new Point(300, 300));
        engine.ProcessFrame(180, 1, false, false, new Point(302, 301));
        var palm = engine.ProcessFrame(200, 0, false, false, new Point(302, 301));
        Assert.False(palm.ShouldClick);

        // Confident finger with same duration clicks normally
        engine.ProcessFrame(400, 1, true, false, new Point(300, 300));
        var finger = engine.ProcessFrame(500, 0, false, false, new Point(302, 301));
        Assert.True(finger.ShouldClick);
    }
}
