using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using LiftClick.Core;

namespace LiftClick.UI;

public partial class MainWindow : Window
{
    private static readonly SolidColorBrush DotReady = new(System.Windows.Media.Color.FromRgb(52, 211, 153));
    private static readonly SolidColorBrush DotWaiting = new(System.Windows.Media.Color.FromRgb(56, 189, 248));
    private static readonly SolidColorBrush DotPaused = new(System.Windows.Media.Color.FromRgb(251, 191, 36));

    private static readonly SolidColorBrush ChipActiveBg = new(System.Windows.Media.Color.FromRgb(19, 34, 51));
    private static readonly SolidColorBrush ChipActiveBorder = new(System.Windows.Media.Color.FromRgb(56, 189, 248));
    private static readonly SolidColorBrush ChipActiveFg = new(System.Windows.Media.Color.FromRgb(186, 230, 253));

    private static readonly SolidColorBrush ChipIdleBg = new(System.Windows.Media.Color.FromRgb(31, 38, 49));
    private static readonly SolidColorBrush ChipIdleBorder = new(System.Windows.Media.Color.FromRgb(45, 54, 68));
    private static readonly SolidColorBrush ChipIdleFg = new(System.Windows.Media.Color.FromRgb(148, 163, 184));

    private readonly LiftClickSettings _settings;
    private readonly TouchpadRawMonitor _monitor;
    private bool _loading;
    private bool _allowClose;

    public event Action<LiftClickSettings>? SettingsChanged;

    internal MainWindow(LiftClickSettings settings, TouchpadRawMonitor monitor)
    {
        _loading = true;
        _settings = settings;
        _monitor = monitor;
        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.EnableDarkTitleBar(hwnd);
        };

        _monitor.TouchpadConnected += label => Dispatcher.BeginInvoke(() =>
        {
            TouchpadStatusText.Text = label;
            UpdateStatusDot();
        });

        RefreshUI();
    }

    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    public void RefreshUI()
    {
        _loading = true;
        ReleaseToggle.IsChecked = _settings.ReleaseToClickEnabled;
        HoldToggle.IsChecked = _settings.HoldGesturesEnabled;
        SpeedSlider.Value = Math.Clamp(_settings.PointerSpeed, 1.0, 3.0);
        UpdateVisuals();
        _loading = false;
    }

    private void UpdateVisuals()
    {
        ReleaseSubtitleText.Text = _settings.ReleaseToClickEnabled
            ? "Glide and lift your finger to left-click instantly"
            : "Paused — press Ctrl+Alt+P or toggle to resume";

        string formatted = _settings.PointerSpeed.ToString("0.0", CultureInfo.InvariantCulture);
        SpeedValueText.Text = _settings.PointerSpeed <= 1.01 ? "1.0× Default" : $"{formatted}×";

        UpdateChip(Preset10, 1.0);
        UpdateChip(Preset15, 1.5);
        UpdateChip(Preset20, 2.0);
        UpdateChip(Preset25, 2.5);
        UpdateStatusDot();
    }

    private void UpdateStatusDot()
    {
        if (!_settings.ReleaseToClickEnabled)
            StatusDot.Fill = DotPaused;
        else if (_monitor.TouchpadDetected)
            StatusDot.Fill = DotReady;
        else
            StatusDot.Fill = DotWaiting;
    }

    private void UpdateChip(System.Windows.Controls.Button chip, double value)
    {
        bool selected = Math.Abs(_settings.PointerSpeed - value) < 0.05;
        chip.Background = selected ? ChipActiveBg : ChipIdleBg;
        chip.BorderBrush = selected ? ChipActiveBorder : ChipIdleBorder;
        chip.Foreground = selected ? ChipActiveFg : ChipIdleFg;
    }

    private void ReleaseToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || _settings is null) return;
        _settings.ReleaseToClickEnabled = ReleaseToggle.IsChecked == true;
        UpdateVisuals();
        SettingsChanged?.Invoke(_settings);
    }

    private void HoldToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || _settings is null) return;
        _settings.HoldGesturesEnabled = HoldToggle.IsChecked == true;
        SettingsChanged?.Invoke(_settings);
    }

    private void SpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || _settings is null) return;
        _settings.PointerSpeed = Math.Round(SpeedSlider.Value, 1);
        UpdateVisuals();
        SettingsChanged?.Invoke(_settings);
    }

    private void PresetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn &&
            double.TryParse(btn.Tag?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
        {
            SpeedSlider.Value = val;
        }
    }

    private void OpenTouchpadSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:devices-touchpad") { UseShellExecute = true });
        }
        catch { }
    }
}
