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
}
