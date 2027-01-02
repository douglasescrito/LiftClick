using System.IO;
using System.Text.Json;
using System.Windows.Automation;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using LiftClick.Core;
using LiftClick.UI;
using Xunit;
using Controls = System.Windows.Controls;
using Media = System.Windows.Media;
using Wpf = System.Windows;

namespace LiftClick.Tests;

public sealed partial class PointerPanelTests(PanelTestThread thread) : IClassFixture<PanelTestThread>
{
    private readonly PanelTestThread _thread = thread;

    [Fact]
    public Task SpeedPresetsAndPrecisionPreserveGesturesAndUserChoice() => _thread.RunAsync(CheckPanel);

    private static void CheckPanel()
    {
        // An older settings file has no AdaptivePrecision property.
        var settings = JsonSerializer.Deserialize<LiftClickSettings>("{}")!;
        var panel = new MainWindow(settings, monitor: null) { CanHideToTray = true };
        try
        {
            var changes = new List<LiftClickSettings>();
            panel.SettingsChanged += s => changes.Add(s.Clone());
            Assert.False(panel.IsVisible);
            Assert.Equal(1.0, settings.PointerSpeed);
            Assert.True(settings.AdaptivePrecision);
            Assert.True(panel.AdaptivePrecisionToggle.IsChecked);
            Assert.False(panel.AdaptivePrecisionToggle.IsEnabled);
            Assert.Equal(Wpf.Visibility.Collapsed, panel.SpeedOwnerNotice.Visibility);
            Assert.Equal(1.0, panel.SpeedSlider.Minimum);
            Assert.Equal(3.0, panel.SpeedSlider.Maximum);
            Assert.Equal(8, panel.SpeedPresets.Children.Count);
            Assert.Equal(Wpf.Visibility.Visible, panel.TrayHint.Visibility);
            Assert.Equal("Quit LiftClick", AutomationProperties.GetName(panel.QuitButton));
            Assert.True(panel.QuitButton.Focusable && panel.QuitButton.IsTabStop);
            Assert.NotNull(panel.QuitButton.FocusVisualStyle);
            int exits = 0;
            panel.QuitRequested += () => exits++;
            panel.QuitButton.RaiseEvent(new Wpf.RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(1, exits);
            Assert.Empty(changes);

            panel.Preset22.RaiseEvent(new Wpf.RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(2.2, Assert.Single(changes).PointerSpeed);
            Assert.Equal(2.2, panel.SpeedSlider.Value);
            Assert.Equal("2.2×", panel.SpeedValueText.Text);
            Assert.Equal("Selected", AutomationProperties.GetItemStatus(panel.Preset22));
            Assert.True(panel.AdaptivePrecisionToggle.IsEnabled);
            Assert.True(panel.AdaptivePrecisionToggle.IsTabStop);
            Assert.NotNull(panel.AdaptivePrecisionToggle.FocusVisualStyle);
            Assert.Equal("Adaptive precision", AutomationProperties.GetName(panel.AdaptivePrecisionToggle));
            Assert.Contains("small buttons", panel.PrecisionHint.Text);

            panel.AdaptivePrecisionToggle.IsChecked = false;
            var stored = JsonSerializer.Serialize(changes[^1]);
            var restored = JsonSerializer.Deserialize<LiftClickSettings>(stored)!;
            Assert.Equal(2.2, restored.PointerSpeed);
            Assert.False(restored.AdaptivePrecision);
            panel.Preset10.RaiseEvent(new Wpf.RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.False(panel.AdaptivePrecisionToggle.IsEnabled);
            panel.SpeedSlider.Value = 2.2;
            Assert.True(panel.AdaptivePrecisionToggle.IsEnabled);
            Assert.False(panel.AdaptivePrecisionToggle.IsChecked);
            panel.AdaptivePrecisionToggle.IsChecked = true;
            Assert.True(settings.AdaptivePrecision);
            Assert.Equal(5, changes.Count);
            Assert.All(changes, s =>
            {
                Assert.True(s.ReleaseToClickEnabled);
                Assert.True(s.HoldGesturesEnabled);
            });

            VerifyOffscreenLayout(panel);
        }
        finally
        {
            panel.ForceClose();
        }
    }

    private static void VerifyOffscreenLayout(MainWindow panel)
    {
        // Detach the content to measure it without showing a window or creating an input monitor.
        var scroll = Assert.IsType<Controls.ScrollViewer>(panel.Content);
        panel.Content = null;
        var surface = new Controls.Border { Background = panel.Background, Child = scroll };
        TextElement.SetFontFamily(surface, panel.FontFamily);
        TextElement.SetForeground(surface, panel.Foreground);
        const int width = 400;
        surface.Measure(new Wpf.Size(width, 360));
        surface.Arrange(new Wpf.Rect(0, 0, width, 360));
        surface.UpdateLayout();
        Assert.True(scroll.ScrollableHeight > 0);
        Assert.True(panel.Preset22.ActualWidth >= 48);
        Assert.True(panel.AdaptivePrecisionToggle.ActualWidth >= 44);
        Assert.True(panel.QuitButton.ActualWidth >= 72 && panel.QuitButton.ActualHeight >= 32);
        var corner = panel.QuitButton.TranslatePoint(new Wpf.Point(), surface);
        Assert.InRange(corner.Y, 0, 45);
        Assert.InRange(corner.X + panel.QuitButton.ActualWidth, width - 60, width);

        string? path = Environment.GetEnvironmentVariable("LIFTCLICK_TEST_SCREENSHOT");
        if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path)) return;
        Assert.Equal(".png", Path.GetExtension(path), ignoreCase: true);
        surface.Measure(new Wpf.Size(width, double.PositiveInfinity));
        int height = (int)Math.Ceiling(surface.DesiredSize.Height);
        surface.Arrange(new Wpf.Rect(0, 0, width, height));
        surface.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)(width * 1.5), (int)Math.Ceiling(height * 1.5),
            144, 144, Media.PixelFormats.Pbgra32);
        bitmap.Render(surface);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    [Fact]
    public Task HoldTimingControlsUpdateSettingsPresetsAndEnforceGap() => _thread.RunAsync(() =>
    {
        var legacy = JsonSerializer.Deserialize<LiftClickSettings>("{}")!;
        Assert.Equal(320, legacy.HoldArmMs);
        Assert.Equal(950, legacy.HoldCancelMs);
        Assert.Equal(380, legacy.DragGraceMs);

        var panel = CreateTestWindow();
        try
        {
            var changes = new List<LiftClickSettings>();
            panel.SettingsChanged += s => changes.Add(s.Clone());

            Assert.Equal("v1.4.1", panel.VersionText.Text);
            Assert.Equal(Wpf.Visibility.Visible, panel.HoldTimingPanel.Visibility);
            Assert.Equal(320, panel.HoldArmSlider.Value);
            Assert.Equal(950, panel.HoldCancelSlider.Value);
            Assert.Equal(380, panel.DragGraceSlider.Value);
            Assert.Equal("320 ms", panel.HoldArmValueText.Text);
            Assert.Equal("950 ms", panel.HoldCancelValueText.Text);
            Assert.Equal("380 ms", panel.DragGraceValueText.Text);
            Assert.Equal("Selected", AutomationProperties.GetItemStatus(panel.HoldPresetDefault));
            Assert.Equal("✓ Default", panel.HoldPresetDefault.Content);

            // Fast preset updates all 3 sliders, subtitle, and emits a single change.
            panel.HoldPresetFast.RaiseEvent(new Wpf.RoutedEventArgs(ButtonBase.ClickEvent));
            var afterFast = Assert.Single(changes);
            Assert.Equal(220, afterFast.HoldArmMs);
            Assert.Equal(750, afterFast.HoldCancelMs);
            Assert.Equal(300, afterFast.DragGraceMs);
            Assert.Equal("220 ms", panel.HoldArmValueText.Text);
            Assert.Equal("750 ms", panel.HoldCancelValueText.Text);
            Assert.Equal("300 ms", panel.DragGraceValueText.Text);
            Assert.Contains("double-click", panel.HoldSubtitleText.Text);
            Assert.Equal("✓ Fast", panel.HoldPresetFast.Content);
            Assert.Equal("Default", panel.HoldPresetDefault.Content);

            // Clicking Fast again must not double the checkmark.
            panel.HoldPresetFast.RaiseEvent(new Wpf.RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal("✓ Fast", panel.HoldPresetFast.Content);

            // Raising HoldArmSlider pushes HoldCancelSlider up to maintain the 150 ms minimum gap.
            panel.HoldArmSlider.Value = 700;
            Assert.Equal(700, changes[^1].HoldArmMs);
            Assert.Equal(850, changes[^1].HoldCancelMs);
            Assert.Equal(850, panel.HoldCancelSlider.Value);

            // Lowering HoldCancelSlider pulls HoldArmSlider down to maintain the 150 ms minimum gap.
            panel.HoldCancelSlider.Value = 500;
            Assert.Equal(500, changes[^1].HoldCancelMs);
            Assert.Equal(350, changes[^1].HoldArmMs);
            Assert.Equal(350, panel.HoldArmSlider.Value);

            // Setting DragGraceSlider to 0 displays "Off".
            panel.DragGraceSlider.Value = 0;
            Assert.Equal(0, changes[^1].DragGraceMs);
            Assert.Equal("Off", panel.DragGraceValueText.Text);

            // JSON round-trip preserves all custom Hold timing settings.
            string json = JsonSerializer.Serialize(changes[^1]);
            var restored = JsonSerializer.Deserialize<LiftClickSettings>(json)!;
            restored.Normalize();
            Assert.Equal(350, restored.HoldArmMs);
            Assert.Equal(500, restored.HoldCancelMs);
            Assert.Equal(0, restored.DragGraceMs);

            // Unchecking HoldToggle collapses the timing panel and updates subtitle.
            panel.HoldToggle.IsChecked = false;
            Assert.Equal(Wpf.Visibility.Collapsed, panel.HoldTimingPanel.Visibility);
            Assert.Equal("Off", panel.HoldSubtitleText.Text);
        }
        finally
        {
            panel.ForceClose();
        }
    });

    [Fact]
    public Task DonateButtonAndDialogExposePixKeyAndVoluntaryDisclaimer() => _thread.RunAsync(() =>
    {
        var panel = CreateTestWindow();
        try
        {
            Assert.Equal(Wpf.Visibility.Visible, panel.DonateButton.Visibility);
            Assert.True(panel.DonateButton.IsTabStop);
            Assert.Equal("Donate to LiftClick", AutomationProperties.GetName(panel.DonateButton));

            var dialog = new DonateWindow();
            try
            {
                Assert.Equal("10822582708", DonateWindow.PixKey);
                Assert.Equal("10822582708", dialog.PixKeyBox.Text);
                Assert.Equal("https://www.paypal.com/qrcodes/p2pqrc/LVL7S46NRSK28", DonateWindow.PayPalUrl);
                Assert.Equal(Wpf.Visibility.Visible, dialog.OpenPayPalButton.Visibility);
                Assert.Equal("Donate via PayPal", AutomationProperties.GetName(dialog.OpenPayPalButton));
                Assert.Contains("Microsoft is not the fundraiser or sponsor", dialog.DisclaimerText.Text);
            }
            finally
            {
                dialog.Close();
            }
        }
        finally
        {
            panel.ForceClose();
        }
    });
}
