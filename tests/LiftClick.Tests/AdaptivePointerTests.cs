using System.Drawing;
using LiftClick.Core;
using Xunit;

namespace LiftClick.Tests;

public sealed class AdaptivePointerTests
{
    private const double Maximum = 2.2;
    private static readonly Rectangle Screen = new(-1200, -720, 1200, 720);
    private static readonly Rectangle[] Button = [new(-400, -308, 16, 16)];

    [Fact]
    public void FastTravelKeepsSelectedSpeedAcrossAnEntireToolbar()
    {
        var pointer = new AdaptivePointer();
        var toolbar = Enumerable.Range(0, 12).Select(i => new Rectangle(-400 + 20 * i, -308, 16, 16)).ToArray();
        for (int i = 0; i < toolbar.Length; i++)
        {
            var point = new Point(toolbar[i].Left + 7, -300);
            Assert.Equal(Maximum, pointer.Gain(point, 20, 0, i * 8, 1, Maximum, toolbar, Screen));
        }
    }

    [Fact]
    public void AtMediumSpeedOnlyTheSlowingHandGetsExtraPrecision()
    {
        static double Approach(AdaptivePointer pointer, int initialDx)
        {
            pointer.Gain(new(-404, -300), initialDx, 0, 0, 1, Maximum, Button, Screen);
            pointer.Gain(new(-400, -300), 4, 0, 8, 1, Maximum, Button, Screen);
            return pointer.Gain(new(-396, -300), 4, 0, 16, 1, Maximum, Button, Screen);
        }

        var braking = new AdaptivePointer();
        double steady = Approach(new(), 4);
        double aiming = Approach(braking, 16);
        double free = new AdaptivePointer().Gain(new(-396, -300), 4, 0, 16, 1, Maximum, [], Screen);
        Assert.Equal(free, steady);
        Assert.True(aiming < steady);
        Assert.Equal(Maximum, braking.Gain(new(-380, -300), 16, 0, 24, 1, Maximum, Button, Screen));
    }

    [Fact]
    public void FineAimIsProgressiveOnApproachAndReleasesWhenLeaving()
    {
        var pointer = new AdaptivePointer();
        double At(int x, int dx, int dy, int ms) =>
            pointer.Gain(new(x, -300), dx, dy, ms, 1, Maximum, Button, Screen);

        Assert.Equal(1, At(-417, 1, 0, 0));
        double approaching = At(-409, 1, 0, 8);
        double near = At(-403, 1, 0, 16);
        Assert.True(.8 < near && near < approaching && approaching < 1);
        Assert.Equal(.8, At(-400, 1, 0, 24));
        Assert.Equal(.8, At(-397, -1, 0, 32));
        Assert.Equal(1, At(-403, -1, 0, 40));
        Assert.Equal(1, At(-403, 0, 1, 48));
    }

    [Fact]
    public void SlowMovementUsesWindowsSpeedWhenTargetsDisappearOrAreTooLarge()
    {
        var pointer = new AdaptivePointer();
        var point = new Point(-396, -300);
        Assert.Equal(.8, pointer.Gain(point, 1, 0, 0, 1, Maximum, Button, Screen));
        Assert.Equal(1, pointer.Gain(point, 1, 0, 8, 1, Maximum, [], Screen));
        Rectangle[] large = [new(-400, -308, 73, 20), new(-400, -308, 20, 49)];
        Assert.Equal(1, pointer.Gain(point, 1, 0, 16, 1, Maximum, large, Screen));
        Assert.Equal(1, pointer.Gain(new(-1, -300), 1, 0, 24, 1, Maximum, [new(1, -308, 16, 16)], Screen));
    }

    [Fact]
    public void SameLogicalSpeedAndTargetSizeGiveSameGainAt150Percent()
    {
        var pointer = new AdaptivePointer();
        var point = new Point(-396, -300);
        Rectangle[] scaled = [new(-400, -308, 108, 72)];
        double normal = pointer.Gain(point, 4, 0, 0, 1, Maximum, [], Screen);
        double highDpi = pointer.Gain(point, 6, 0, 8, 1.5, Maximum, [], Screen);
        Assert.Equal(normal, highDpi);
        Assert.Equal(.8, new AdaptivePointer().Gain(point, 3, 0, 0, 1.5, Maximum, scaled, Screen));
        Assert.Equal(1, new AdaptivePointer().Gain(point, 2, 0, 0, 1, Maximum, scaled, Screen));
    }

    [Fact]
    public void ConsistentSpeedAcrossDifferentSamplingIntervals()
    {
        var pointer = new AdaptivePointer();
        var point = new Point(-396, -300);
        double regular = pointer.Gain(point, 0, 4, 0, 1, Maximum, [], Screen);
        Assert.True(regular > 1 && regular < Maximum);
        Assert.Equal(regular, pointer.Gain(point, 0, 2, 4, 1, Maximum, [], Screen));
        Assert.Equal(regular, pointer.Gain(point, 0, 6, 16, 1, Maximum, [], Screen));
    }

    [Fact]
    public void ResetIdleAndMonitorChangesDiscardTravelHistory()
    {
        var pointer = new AdaptivePointer();
        var point = new Point(-396, -300);
        pointer.Gain(point, 24, 0, 0, 1, Maximum, Button, Screen);
        pointer.Reset();
        Assert.Equal(.8, pointer.Gain(point, 1, 0, 8, 1, Maximum, Button, Screen));
        pointer.Gain(point, 24, 0, 16, 1, Maximum, Button, Screen);
        Assert.Equal(.8, pointer.Gain(point, 1, 0, 100, 1, Maximum, Button, Screen));
        pointer.Gain(new(20, 20), 24, 0, 108, 1, Maximum, [], new(0, 0, 1200, 720));
        Assert.Equal(.8, pointer.Gain(point, 1, 0, 116, 1, Maximum, Button, Screen));
    }

    [Fact]
    public void StationaryPointerAndDefaultSpeedStayNeutral()
    {
        var pointer = new AdaptivePointer();
        var point = new Point(-396, -300);
        Assert.Equal(1, pointer.Gain(point, 0, 0, 0, 1, Maximum, Button, Screen));
        Assert.Equal(1, pointer.Gain(point, 1, 0, 8, 1, 1, Button, Screen));
        Assert.Equal(1.5, pointer.Gain(point, 12, 0, 16, 1, 1.5, Button, Screen));
    }
}
