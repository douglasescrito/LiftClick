using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using LiftClick.Core;
using Drawing = System.Drawing;

namespace LiftClick.UI;

public partial class HoldIndicatorWindow : Window
{
    private static readonly SolidColorBrush BrushArmedStroke = new(System.Windows.Media.Color.FromArgb(245, 56, 189, 248));
    private static readonly SolidColorBrush BrushArmedFill = new(System.Windows.Media.Color.FromArgb(245, 224, 242, 254));
    private static readonly SolidColorBrush BrushRestedDot = new(System.Windows.Media.Color.FromArgb(180, 251, 191, 36));
    private static readonly SolidColorBrush BrushRestedRing = new(System.Windows.Media.Color.FromArgb(120, 148, 163, 184));
    private static readonly SolidColorBrush BrushDrag = new(System.Windows.Media.Color.FromArgb(240, 52, 211, 153));
    private static readonly SolidColorBrush BrushGrace = new(System.Windows.Media.Color.FromArgb(225, 167, 139, 250));

    public HoldIndicatorWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(
                hwnd,
                NativeMethods.GWL_EXSTYLE,
                ex | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);
        };
    }

    public void UpdateState(HoldVisualState state, Drawing.Point screenPt)
    {
        if (state == HoldVisualState.Hidden)
        {
            if (IsVisible) Hide();
            return;
        }

        switch (state)
        {
            case HoldVisualState.HoldArmed:
                OuterRing.Stroke = BrushArmedStroke;
                InnerDot.Fill = BrushArmedFill;
                break;
            case HoldVisualState.Rested:
                OuterRing.Stroke = BrushRestedRing;
                InnerDot.Fill = BrushRestedDot;
                break;
            case HoldVisualState.Dragging:
                OuterRing.Stroke = BrushDrag;
                InnerDot.Fill = BrushDrag;
                break;
            case HoldVisualState.DragGrace:
                OuterRing.Stroke = BrushGrace;
                InnerDot.Fill = BrushGrace;
                break;
        }

        var src = PresentationSource.FromVisual(this);
        double scaleX = src?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double scaleY = src?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;
        Left = screenPt.X * scaleX + 14;
        Top = screenPt.Y * scaleY + 14;

        if (!IsVisible) Show();
    }
}
