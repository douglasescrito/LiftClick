using System.Drawing;
using LiftClick.Core;
using Xunit;

namespace LiftClick.Tests;

public sealed class PointerSpeedTests
{
    private sealed class Pointer : IPointerPlatform
    {
        public Point Position = new(100, 100);
        public bool MyToolsBoostActive { get; set; }
        public bool ButtonDown { get; set; }
        public Rectangle Desktop => new(-1920, 0, 3840, 1080);
        public int Moves, Queries, Clears;
        public bool JumpWhileReading, FailMove;
        public Action? DuringSample;
        public Rectangle[] Targets = [new(92, 92, 26, 26)];
        public bool Read(out Point point) { point = Position; return true; }
        public bool Move(Point point)
        {
            Moves++;
            if (FailMove) return false;
            Position = point;
            return true;
        }
        public (Rectangle, double) Display(Point p) => (new Rectangle(p.X < 0 ? -1920 : 0, 0, 1920, 1080), 1);
        public Rectangle[] Nearby(Point point, double scale, Rectangle bounds, int dx, int dy)
        {
            Queries++;
            if (JumpWhileReading) Position = new(600, 400);
            DuringSample?.Invoke();
            return Targets;
        }
        public void ClearTargets() => Clears++;
    }

    [Fact]
    public void FastTravelScalesOnceAndAimingPreservesFractionalSteps()
    {
        var pointer = new Pointer();
        var speed = new PointerSpeed(pointer);
        var settings = new LiftClickSettings { PointerSpeed = 2.2 };
        speed.Tick(settings, 0, false);
        pointer.Position.Offset(10, 0);
        speed.Tick(settings, 8, false);
        Assert.Equal(new Point(122, 100), pointer.Position);
        speed.Tick(settings, 16, false);
        Assert.Equal(1, pointer.Moves);
        pointer.Targets = [new(115, 90, 26, 26)];
        for (int i = 0; i < 10; i++)
        {
            pointer.Position.Offset(1, 0);
            speed.Tick(settings, 200 + i * 8, false);
        }
        Assert.Equal(new Point(130, 100), pointer.Position);
        pointer.Position.Offset(-10, 0);
        speed.Tick(settings, 280, false);
        Assert.Equal(new Point(108, 100), pointer.Position);
        Assert.Equal(4, pointer.Moves);
    }

    [Fact]
    public void LegacySpeedAndDefaultDoNotSampleControls()
    {
        var pointer = new Pointer();
        var speed = new PointerSpeed(pointer);
        var settings = new LiftClickSettings();
        speed.Tick(settings, 0, false);
        pointer.Position.Offset(10, 0);
        speed.Tick(settings, 8, false);
        Assert.Equal(0, pointer.Moves);
        settings.PointerSpeed = 2.2;
        settings.AdaptivePrecision = false;
        speed.Tick(settings, 16, false);
        for (int i = 1; i <= 5; i++)
        {
            pointer.Position.Offset(1, 0);
            speed.Tick(settings, 16 + i * 8, false);
        }
        Assert.Equal(121, pointer.Position.X);
        Assert.Equal(0, pointer.Queries);
    }

    [Fact]
    public void OwnerChangeSuppressesMovementAndResumesFromANewBaseline()
    {
        var pointer = new Pointer();
        var speed = new PointerSpeed(pointer);
        List<bool> changes = [];
        speed.OwnerChanged += changes.Add;
        var settings = new LiftClickSettings { PointerSpeed = 2.2 };
        speed.Tick(settings, 0, false);
        pointer.MyToolsBoostActive = true;
        pointer.Position.Offset(10, 0);
        speed.Tick(settings, 8, false);
        Assert.True(speed.ManagedByMyTools);
        pointer.Position.Offset(150, 0);
        speed.Tick(settings, 50, false);
        pointer.MyToolsBoostActive = false;
        speed.Tick(settings, 400, false);
        Assert.Equal(0, pointer.Moves);
        pointer.Position.Offset(10, 0);
        speed.Tick(settings, 408, false);
        Assert.Equal(282, pointer.Position.X);
        Assert.Equal(new[] { true, false }, changes);
    }

    [Fact]
    public void SessionMarkerIsReleasedImmediately()
    {
        string name = $@"Local\LiftClick_Test_{Guid.NewGuid():N}";
        Assert.False(WindowsPointer.HasMarker(name));
        using (var signal = new EventWaitHandle(true, EventResetMode.ManualReset, name))
            Assert.True(WindowsPointer.HasMarker(name));
        Assert.False(WindowsPointer.HasMarker(name));
    }

    [Fact]
    public void IgnoresDragsGesturesExternalMovesAndDisplayChanges()
    {
        var pointer = new Pointer();
        var speed = new PointerSpeed(pointer);
        var settings = new LiftClickSettings { PointerSpeed = 2.2 };
        speed.Tick(settings, 0, false);
        pointer.Position.Offset(10, 0);
        speed.Tick(settings, 8, true);
        speed.Tick(settings, 16, false);
        pointer.ButtonDown = true;
        pointer.Position.Offset(10, 0);
        speed.Tick(settings, 24, false);
        pointer.ButtonDown = false;
        pointer.Position = new(-30, 100);
        speed.Tick(settings, 32, false);
        pointer.Position = new(-330, 100);
        speed.Tick(settings, 40, false);
        Assert.Equal(0, pointer.Queries);
        pointer.JumpWhileReading = true;
        pointer.Position.Offset(-10, 0);
        speed.Tick(settings, 48, false);
        Assert.Equal(new Point(600, 400), pointer.Position);
        Assert.Equal(0, pointer.Moves);
        pointer.JumpWhileReading = false;
        pointer.FailMove = true;
        speed.Tick(settings, 56, false);
        pointer.Position.Offset(-10, 0);
        speed.Tick(settings, 64, false);
        speed.Tick(settings, 72, false);
        Assert.Equal(1, pointer.Moves);
        Assert.Equal(new Point(590, 400), pointer.Position);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LiftDiscardsUnprocessedMovementBeforeTheNextTick(bool adaptive)
    {
        var pointer = new Pointer();
        var speed = new PointerSpeed(pointer);
        var settings = new LiftClickSettings { PointerSpeed = 2.2, AdaptivePrecision = adaptive };
        speed.Tick(settings, 0, false);
        pointer.Position.Offset(12, 0);
        speed.Tick(settings, 8, false);
        Assert.Equal(1, pointer.Moves);

        pointer.Position.Offset(7, -2);
        var lift = pointer.Position;
        speed.Reset();
        speed.Tick(settings, 16, false);
        speed.Tick(settings, 24, false);
        Assert.Equal(lift, pointer.Position);
        Assert.Equal(1, pointer.Moves);

        pointer.Position.Offset(10, 0);
        speed.Tick(settings, 32, false);
        Assert.Equal(new Point(lift.X + 22, lift.Y), pointer.Position);
        Assert.Equal(2, pointer.Moves);
    }

    [Fact]
    public void AdaptiveIdleClearsRemaindersAfterSixtyMillisecondsWithoutCountingAsMovement()
    {
        var pointer = new Pointer();
        var speed = new PointerSpeed(pointer);
        var settings = new LiftClickSettings { PointerSpeed = 2.2 };
        speed.Tick(settings, 0, false);
        pointer.Position.Offset(2, 0); // 0.8× leaves a -0.4 px remainder.
        speed.Tick(settings, 8, false);
        speed.Tick(settings, 68, false);
        Assert.Equal(0, pointer.Clears);
        speed.Tick(settings, 69, false);
        speed.Tick(settings, 75, false);
        Assert.Equal(1, pointer.Clears);
        Assert.Equal(8, speed.LastMoveMs);
        pointer.Position.Offset(1, 0);
        speed.Tick(settings, 76, false);
        Assert.Equal(new Point(103, 100), pointer.Position);
        Assert.Equal(0, pointer.Moves);
    }

    [Theory]
    [InlineData(true, 240, 1)]
    [InlineData(true, 241, 0)]
    [InlineData(false, 220, 1)]
    [InlineData(false, 221, 0)]
    public void SpeedModeSetsTheMaximumTravelSample(bool adaptive, int step, int moves)
    {
        var pointer = new Pointer();
        var speed = new PointerSpeed(pointer);
        var settings = new LiftClickSettings { PointerSpeed = 2.2, AdaptivePrecision = adaptive };
        speed.Tick(settings, 0, false);
        pointer.Position.Offset(0, step);
        speed.Tick(settings, 8, false);
        Assert.Equal(moves, pointer.Moves);
    }

    [Fact]
    public void FastTravelIncludesForwardMovementDuringTheSampleExactlyOnce()
    {
        var pointer = new Pointer();
        var speed = new PointerSpeed(pointer);
        var settings = new LiftClickSettings { PointerSpeed = 2.2 };
        speed.Tick(settings, 0, false);
        pointer.Position.Offset(10, 0);
        pointer.DuringSample = () => pointer.Position.Offset(5, 0);
        speed.Tick(settings, 8, false);
        pointer.DuringSample = null;
        speed.Tick(settings, 16, false);
        Assert.Equal(new Point(133, 100), pointer.Position);
        Assert.Equal(1, pointer.Moves);
    }

    [Theory]
    [InlineData(10, -2, 0)]     // Reversal
    [InlineData(10, 0, 3)]      // Perpendicular
    [InlineData(-10, -95, 0)]   // Same direction, different display
    [InlineData(10, 231, 0)]    // Total displacement over 240 px
    [InlineData(4, 3, 0)]       // Below full speed
    public void RejectsStaleCorrectionsWithoutReplayingThem(int step, int extraX, int extraY)
    {
        var pointer = new Pointer();
        var speed = new PointerSpeed(pointer);
        var settings = new LiftClickSettings { PointerSpeed = 2.2 };
        speed.Tick(settings, 0, false);
        pointer.Position.Offset(step, 0);
        pointer.DuringSample = () => pointer.Position.Offset(extraX, extraY);
        speed.Tick(settings, 8, false);
        pointer.DuringSample = null;
        speed.Tick(settings, 16, false);
        Assert.Equal(new Point(100 + step + extraX, 100 + extraY), pointer.Position);
        Assert.Equal(0, pointer.Moves);
    }
}
