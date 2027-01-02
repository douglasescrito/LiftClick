using System.Drawing;
using LiftClick.Core;
using Xunit;

namespace LiftClick.Tests;

public class LiftActionsTests
{
    private sealed class Mouse : IPointerPlatform, ILiftOutput
    {
        public Point Position = new(208, 206);
        public nint Window = 12;
        public List<Point> Moves { get; } = [];
        public List<Point> Clicks { get; } = [];
        public Point? Down { get; private set; }
        public bool MyToolsBoostActive => false;
        public bool ButtonDown { get; set; }
        public Rectangle Desktop => new(0, 0, 1920, 1080);
        public bool Read(out Point point) { point = Position; return true; }
        public bool Move(Point point) { Moves.Add(point); Position = point; return true; }
        public (Rectangle, double) Display(Point point) => (Desktop, 1);
        public Rectangle[] Nearby(Point point, double scale, Rectangle bounds, int dx, int dy) => [];
        public void ClearTargets() { }
        public bool Click() { Clicks.Add(Position); return true; }
        public bool Press() { Down = Position; return true; }
        public void Release() { Down = null; }
        public nint WindowAt(Point point) => Window;
    }

    [Fact]
    public void MouseInputContainsOnlyButtonTransitions()
    {
        var inputs = NativeMethods.ClickInputs();
        Assert.Collection(inputs, down => Assert.Equal(NativeMethods.MOUSEEVENTF_LEFTDOWN, down.mi.dwFlags),
            up => Assert.Equal(NativeMethods.MOUSEEVENTF_LEFTUP, up.mi.dwFlags));
        Assert.All(inputs, item =>
        {
            Assert.Equal(NativeMethods.INPUT_MOUSE, item.type);
            Assert.Equal(0, item.mi.dx);
            Assert.Equal(0, item.mi.dy);
        });
    }

    [Fact]
    public void SingleAndDoubleClickNeverMoveThePointerEvenWithStaleCoordinates()
    {
        var mouse = new Mouse();
        var actions = new LiftActions(mouse, mouse);
        var old = new Point(200, 200);
        Assert.True(actions.Execute(ClickDecision.Single(old.X, old.Y), old, 10));
        Assert.True(actions.Execute(ClickDecision.Double(old.X, old.Y), old, 400));
        actions.CompleteIfDue(419);
        Assert.Equal(2, mouse.Clicks.Count);
        actions.CompleteIfDue(420);
        actions.CompleteIfDue(430);
        Assert.Equal(3, mouse.Clicks.Count);
        Assert.All(mouse.Clicks, point => Assert.Equal(new Point(208, 206), point));
        Assert.Empty(mouse.Moves);
    }

    [Theory]
    [InlineData("move")]
    [InlineData("window")]
    [InlineData("cancel")]
    [InlineData("button")]
    [InlineData("late")]
    public void SecondClickDoesNotFollowAChangedTarget(string change)
    {
        var mouse = new Mouse();
        var actions = new LiftActions(mouse, mouse);
        Assert.True(actions.Execute(ClickDecision.Double(208, 206), mouse.Position, 0));
        if (change == "move") mouse.Position.Offset(2, 0);
        if (change == "window") mouse.Window++;
        if (change == "cancel") actions.CancelSecondClick();
        if (change == "button") mouse.ButtonDown = true;
        actions.CompleteIfDue(change == "late" ? 101 : 20);
        Assert.Single(mouse.Clicks);
        Assert.Empty(mouse.Moves);
    }

    [Fact]
    public void DragStartsAtAnchorAndKeepsTheFirstPull()
    {
        var mouse = new Mouse();
        var actions = new LiftActions(mouse, mouse);
        var pulled = mouse.Position;
        Assert.True(actions.Execute(ClickDecision.BeginDrag(200, 200), pulled, 0));
        Assert.Equal(new Point(200, 200), mouse.Down);
        Assert.Equal(pulled, mouse.Position);
        Assert.True(actions.Execute(ClickDecision.FinishDrag(), pulled, 100));
        Assert.Null(mouse.Down);
        Assert.Empty(mouse.Clicks);
    }

    [Fact]
    public void CancellingDragConsumesTheRemainingLift()
    {
        var engine = new LiftClickEngine();
        var p = new Point(200, 200);
        engine.ProcessFrame(0, 1, true, false, p);
        engine.Tick(330, p, true);
        p.Offset(8, 0);
        Assert.Equal(LiftActionKind.StartDrag, engine.ProcessFrame(350, 1, true, false, p).Kind);
        Assert.Equal(ClickDecision.FinishDrag(), engine.CancelDrag());
        Assert.Equal(ClickDecision.None, engine.ProcessFrame(360, 0, false, false, p));
    }

    [Fact]
    public void HighResolutionPumpCanWaitWithoutAnInputDevice()
    {
        using var pump = new InputMessagePump();
        pump.Wait(8);
        Assert.True(pump.DispatchPending());
    }
}
