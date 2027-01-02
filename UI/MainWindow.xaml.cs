using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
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

    private const int WmSysCommand = 0x0112;
    private const int ScMinimize = 0xF020;

    internal static string AppVersionLabel
    {
        get
        {
            var v = typeof(MainWindow).Assembly.GetName().Version;
            return v is null ? "v1.4.0" : $"v{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    private readonly LiftClickSettings _settings;
    private readonly TouchpadRawMonitor? _monitor;
    private HwndSource? _hwndSource;
    private bool _loading;
    private bool _allowClose;
    private bool _canHideToTray;

    public event Action<LiftClickSettings>? SettingsChanged;
    internal event Action? QuitRequested;
    internal Func<bool>? VerifyTray { get; set; }

    internal bool CanHideToTray
    {
        get => _canHideToTray;
        set
        {
            _canHideToTray = value;
            TrayHint.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (value) TrayUnavailableNotice.Visibility = Visibility.Collapsed;
        }
    }

    internal MainWindow(LiftClickSettings settings, TouchpadRawMonitor? monitor)
    {
        _loading = true;
        _settings = settings;
        _monitor = monitor;
        InitializeComponent();
        VersionText.Text = AppVersionLabel;

        MaxHeight = SystemParameters.WorkArea.Height;
        SourceInitialized += (_, _) =>
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.EnableDarkTitleBar(hwnd);
            _hwndSource = HwndSource.FromHwnd(hwnd);
            _hwndSource?.AddHook(OnWindowMessage);
            void FitToScreen()
            {
                var area = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
                MaxHeight = area.Height / VisualTreeHelper.GetDpi(this).DpiScaleY;
            }
            FitToScreen();
            LocationChanged += (_, _) => FitToScreen();
            DpiChanged += (_, _) => FitToScreen();
        };

        Closed += (_, _) =>
        {
            _hwndSource?.RemoveHook(OnWindowMessage);
            _hwndSource = null;
        };

        if (monitor is not null)
        {
            monitor.TouchpadConnected += OnTouchpadConnected;
            monitor.SpeedOwnerChanged += OnSpeedOwnerChanged;
            Closed += (_, _) =>
            {
                monitor.TouchpadConnected -= OnTouchpadConnected;
                monitor.SpeedOwnerChanged -= OnSpeedOwnerChanged;
            };
        }

        RefreshUI();
    }

    private void OnTouchpadConnected(string label)
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_allowClose) return;
            TouchpadStatusText.Text = label;
            UpdateStatusDot();
        });
    }

    private void OnSpeedOwnerChanged(bool _)
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (!_allowClose) UpdateSpeedOwnerNotice();
        });
    }

    private void UpdateSpeedOwnerNotice() =>
        SpeedOwnerNotice.Visibility = _monitor?.SpeedManagedByMyTools == true ? Visibility.Visible : Visibility.Collapsed;

    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    private void QuitButton_Click(object sender, RoutedEventArgs e) => QuitRequested?.Invoke();

    private void HideToTrayOrWarn()
    {
        // Explorer may have restarted since the icon was first registered.
        try { CanHideToTray = VerifyTray?.Invoke() ?? CanHideToTray; }
        catch { CanHideToTray = false; }
        if (CanHideToTray)
        {
            Hide();
        }
        else
        {
            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
                Dispatcher.BeginInvoke(() =>
                {
                    if (!_allowClose && WindowState == WindowState.Minimized)
                        WindowState = WindowState.Normal;
                });
            }
            TrayUnavailableNotice.Visibility = Visibility.Visible;
            TrayUnavailableNotice.BringIntoView();
            QuitButton.Focus();
        }
    }

    private nint OnWindowMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmSysCommand && ((int)wParam & 0xFFF0) == ScMinimize && !_allowClose)
        {
            handled = true;
            HideToTrayOrWarn();
        }
        return 0;
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (!_allowClose && WindowState == WindowState.Minimized)
        {
            HideToTrayOrWarn();
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            HideToTrayOrWarn();
            return;
        }
        base.OnClosing(e);
    }

    public void RefreshUI()
    {
        _loading = true;
        _settings.Normalize();
        ReleaseToggle.IsChecked = _settings.ReleaseToClickEnabled;
        HoldToggle.IsChecked = _settings.HoldGesturesEnabled;
        HoldArmSlider.Value = _settings.HoldArmMs;
        HoldCancelSlider.Value = _settings.HoldCancelMs;
        DragGraceSlider.Value = _settings.DragGraceMs;
        AdaptivePrecisionToggle.IsChecked = _settings.AdaptivePrecision;
        SpeedSlider.Value = Math.Clamp(_settings.PointerSpeed, 1.0, 3.0);
        UpdateSpeedOwnerNotice();
        UpdateVisuals();
        _loading = false;
    }

    private void UpdateVisuals()
    {
        ReleaseSubtitleText.Text = _settings.ReleaseToClickEnabled
            ? "Lift finger to click"
            : "Paused (Ctrl+Alt+P)";

        HoldTimingPanel.Visibility = _settings.HoldGesturesEnabled ? Visibility.Visible : Visibility.Collapsed;
        HoldSubtitleText.Text = _settings.HoldGesturesEnabled
            ? "Lift: double-click · Pull: drag · Rest: cancel"
            : "Off";
        HoldArmValueText.Text = $"{_settings.HoldArmMs} ms";
        HoldCancelValueText.Text = $"{_settings.HoldCancelMs} ms";
        DragGraceValueText.Text = _settings.DragGraceMs == 0 ? "Off" : $"{_settings.DragGraceMs} ms";
        UpdateHoldPresetChip(HoldPresetFast, "Fast");
        UpdateHoldPresetChip(HoldPresetDefault, "Default");
        UpdateHoldPresetChip(HoldPresetRelaxed, "Relaxed");

        string formatted = _settings.PointerSpeed.ToString("0.0", CultureInfo.InvariantCulture);
        SpeedValueText.Text = _settings.PointerSpeed <= 1.01 ? "1.0×" : $"{formatted}×";

        AdaptivePrecisionToggle.IsEnabled = _settings.PointerSpeed > 1.01;
        PrecisionHint.Text = AdaptivePrecisionToggle.IsEnabled
            ? "Slows down near small buttons"
            : "Requires speed above 1.0×";
        foreach (System.Windows.Controls.Button chip in SpeedPresets.Children)
            UpdateChip(chip);
        UpdateStatusDot();
    }

    private void UpdateStatusDot()
    {
        if (!_settings.ReleaseToClickEnabled)
            StatusDot.Fill = DotPaused;
        else if (_monitor?.TouchpadDetected == true)
            StatusDot.Fill = DotReady;
        else
            StatusDot.Fill = DotWaiting;
    }

    private void UpdateChip(System.Windows.Controls.Button chip)
    {
        if (!double.TryParse(chip.Tag?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            return;
        bool selected = Math.Abs(_settings.PointerSpeed - value) < 0.05;
        chip.Content = selected ? $"✓ {chip.Tag}×" : $"{chip.Tag}×";
        AutomationProperties.SetName(chip, $"Pointer speed {chip.Tag}×");
        AutomationProperties.SetItemStatus(chip, selected ? "Selected" : string.Empty);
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
        UpdateVisuals();
        SettingsChanged?.Invoke(_settings);
    }

    private void HoldArmSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || _settings is null) return;
        int arm = (int)Math.Round(HoldArmSlider.Value / 10.0) * 10;
        _settings.HoldArmMs = Math.Clamp(arm, LiftClickSettings.MinHoldArmMs, LiftClickSettings.MaxHoldArmMs);
        int minCancel = _settings.HoldArmMs + LiftClickSettings.MinHoldWindowGapMs;
        if (_settings.HoldCancelMs < minCancel)
        {
            int snappedCancel = Math.Min(LiftClickSettings.MaxHoldCancelMs, ((minCancel + 49) / 50) * 50);
            _settings.HoldCancelMs = snappedCancel;
            _loading = true;
            HoldCancelSlider.Value = snappedCancel;
            _loading = false;
        }
        UpdateVisuals();
        SettingsChanged?.Invoke(_settings);
    }

    private void HoldCancelSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || _settings is null) return;
        int cancel = (int)Math.Round(HoldCancelSlider.Value / 50.0) * 50;
        _settings.HoldCancelMs = Math.Clamp(cancel, LiftClickSettings.MinHoldCancelMs, LiftClickSettings.MaxHoldCancelMs);
        int maxArm = _settings.HoldCancelMs - LiftClickSettings.MinHoldWindowGapMs;
        if (_settings.HoldArmMs > maxArm)
        {
            int snappedArm = Math.Max(LiftClickSettings.MinHoldArmMs, (maxArm / 10) * 10);
            _settings.HoldArmMs = snappedArm;
            _loading = true;
            HoldArmSlider.Value = snappedArm;
            _loading = false;
        }
        UpdateVisuals();
        SettingsChanged?.Invoke(_settings);
    }

    private void DragGraceSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || _settings is null) return;
        int grace = (int)Math.Round(DragGraceSlider.Value / 20.0) * 20;
        _settings.DragGraceMs = Math.Clamp(grace, LiftClickSettings.MinDragGraceMs, LiftClickSettings.MaxDragGraceMs);
        UpdateVisuals();
        SettingsChanged?.Invoke(_settings);
    }

    private void HoldPresetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || _settings is null || sender is not System.Windows.Controls.Button btn) return;
        if (!TryParseHoldPreset(btn.Tag?.ToString(), out int arm, out int cancel, out int grace)) return;
        _settings.HoldArmMs = arm;
        _settings.HoldCancelMs = cancel;
        _settings.DragGraceMs = grace;
        _settings.Normalize();
        _loading = true;
        HoldArmSlider.Value = _settings.HoldArmMs;
        HoldCancelSlider.Value = _settings.HoldCancelMs;
        DragGraceSlider.Value = _settings.DragGraceMs;
        _loading = false;
        UpdateVisuals();
        SettingsChanged?.Invoke(_settings);
    }

    private void UpdateHoldPresetChip(System.Windows.Controls.Button chip, string label)
    {
        bool selected = TryParseHoldPreset(chip.Tag?.ToString(), out int arm, out int cancel, out int grace)
            && _settings.HoldArmMs == arm
            && _settings.HoldCancelMs == cancel
            && _settings.DragGraceMs == grace;
        chip.Content = selected ? $"✓ {label}" : label;
        AutomationProperties.SetName(chip, $"Hold timing preset {label}");
        AutomationProperties.SetItemStatus(chip, selected ? "Selected" : string.Empty);
        chip.Background = selected ? ChipActiveBg : ChipIdleBg;
        chip.BorderBrush = selected ? ChipActiveBorder : ChipIdleBorder;
        chip.Foreground = selected ? ChipActiveFg : ChipIdleFg;
    }

    private static bool TryParseHoldPreset(string? tag, out int arm, out int cancel, out int grace)
    {
        arm = cancel = grace = 0;
        if (string.IsNullOrWhiteSpace(tag)) return false;
        string[] parts = tag.Split(',');
        return parts.Length == 3
            && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out arm)
            && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out cancel)
            && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out grace);
    }

    private void AdaptivePrecision_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.AdaptivePrecision = AdaptivePrecisionToggle.IsChecked == true;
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

    private void DonateButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new DonateWindow();
        if (IsLoaded && IsVisible) dialog.Owner = this;
        dialog.ShowDialog();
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
