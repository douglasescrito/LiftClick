using System.Drawing;

namespace LiftClick.Core;

internal interface ILiftOutput
{
    bool Click();
    bool Press();
    void Release();
    nint WindowAt(Point point);
}

internal sealed class WindowsLiftOutput : ILiftOutput
{
    public bool Click() => NativeMethods.SendLeftClick();
    public bool Press() => NativeMethods.SendLeftDown();
    public void Release() => NativeMethods.SendLeftUp();
    public nint WindowAt(Point point) =>
        NativeMethods.WindowFromPhysicalPoint(new NativeMethods.POINT { X = point.X, Y = point.Y });
}

/// <summary>All button actions run on the input thread. Only drag start has an anchor.</summary>
internal sealed class LiftActions(IPointerPlatform pointer, ILiftOutput output)
{
    internal const int DoubleClickGapMs = 20;
    private Point _firstPoint;
    private nint _firstWindow;
    internal double NextClickMs { get; private set; } = double.PositiveInfinity;

    internal void CancelSecondClick() => NextClickMs = double.PositiveInfinity;

    internal void CompleteIfDue(double nowMs)
    {
        if (nowMs < NextClickMs) return;
        double due = NextClickMs;
        CancelSecondClick();
        if (nowMs - due <= 80 && !pointer.ButtonDown && pointer.Read(out var current) &&
            current == _firstPoint && output.WindowAt(current) == _firstWindow)
            output.Click();
    }

    internal bool Execute(ClickDecision action, Point current, double nowMs)
    {
        CancelSecondClick();
        switch (action.Kind)
        {
            case LiftActionKind.SingleClick:
                return !pointer.ButtonDown && output.Click();
            case LiftActionKind.DoubleClick:
                if (pointer.ButtonDown || !pointer.Read(out _firstPoint)) return false;
                _firstWindow = output.WindowAt(_firstPoint);
                if (!output.Click()) return false;
                if (_firstWindow != 0) NextClickMs = nowMs + DoubleClickGapMs;
                return true;
            case LiftActionKind.StartDrag:
                var anchor = new Point(action.X, action.Y);
                if (pointer.ButtonDown || !pointer.Read(out var before) || before != current) return false;
                if (anchor == current) return output.Press();
                if (!pointer.Move(anchor)) return false;
                try
                {
                    return pointer.Read(out var start) && start == anchor && output.Press();
                }
                finally
                {
                    // Retain the first pull, unless a newer movement has already arrived.
                    if (pointer.Read(out var latest) && latest == anchor) pointer.Move(current);
                }
            case LiftActionKind.EndDrag:
                output.Release();
                return true;
            default:
                return false;
        }
    }
}
