using System.Threading;
using System.Windows;
using LiftClick.Core;
using LiftClick.UI;

namespace LiftClick;

public partial class App : System.Windows.Application
{
    private const string MutexName = "Local\\LiftClick_SingleInstance_v1";
    private const string WakeEventName = "Local\\LiftClick_ShowWindow_v1";

    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _wakeEvent;
    private Thread? _wakeListener;
    private volatile bool _exiting;
    private LiftClickSettings _settings = new();
    private TouchpadRawMonitor? _monitor;
    private MainWindow? _mainWindow;
    private HoldIndicatorWindow? _holdIndicator;
    private TrayIcon? _trayIcon;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--verify-quit-button"] or ["--verify-quit-menu"])
        {
            VerifyQuit(e.Args[0] == "--verify-quit-menu");
            return;
        }

        _singleInstanceMutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            try
            {
                using var existing = EventWaitHandle.OpenExisting(WakeEventName);
                existing.Set();
            }
            catch (WaitHandleCannotBeOpenedException) { }
            catch (UnauthorizedAccessException) { }
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            Shutdown();
            return;
        }

        var wake = _wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);
        _wakeListener = new Thread(() =>
        {
            while (!_exiting)
            {
                wake.WaitOne();
                if (!_exiting) Dispatcher.BeginInvoke(ShowMainWindow);
            }
        }) { IsBackground = true, Name = "LiftClick-WakeListener" };
        _wakeListener.Start();

        _settings = LiftClickSettings.Load();
        try { _holdIndicator = new HoldIndicatorWindow(); } catch { }

        _monitor = new TouchpadRawMonitor(_settings);
        _monitor.ToggleHotkeyPressed += () =>
        {
            if (!_exiting) Dispatcher.BeginInvoke(ToggleEnabled);
        };
        _monitor.VisualStateChanged += (state, pt) =>
        {
            if (_exiting) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (!_exiting) _holdIndicator?.UpdateState(state, pt);
            });
        };

        var panel = new MainWindow(_settings, _monitor);
        panel.SettingsChanged += OnSettingsChanged;
        ShowPanel(panel);
        ScheduleTrayPromotion();
    }

    private void ScheduleTrayPromotion()
    {
        PromoteTrayIconOnce();
        foreach (int delayMs in new[] { 500, 1500 })
        {
            _ = Task.Delay(delayMs).ContinueWith(_ =>
            {
                if (!_exiting) PromoteTrayIconOnce();
            }, TaskScheduler.Default);
        }
    }

    private void PromoteTrayIconOnce()
    {
        if (_exiting) return;
        if (TrayIcon.PromoteNextToClock(force: false) > 0 && !_exiting)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (!_exiting) _trayIcon?.EnsureRegistered();
            });
        }
    }

    private void ShowPanel(MainWindow panel)
    {
        _mainWindow = panel;
        panel.QuitRequested += ExitApp;
        panel.VerifyTray = EnsureTray;
        panel.Show();
        panel.CanHideToTray = EnsureTray();
    }

    private bool EnsureTray()
    {
        if (_exiting || _mainWindow == null) return false;
        try
        {
            _trayIcon ??= new TrayIcon(_mainWindow, _settings.ReleaseToClickEnabled,
                ShowMainWindow,
                () => Dispatcher.BeginInvoke(ToggleEnabled),
                () => Dispatcher.BeginInvoke(ExitApp), TrayAvailabilityChanged);
            return _trayIcon.EnsureRegistered();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException
            or ArgumentException or System.IO.IOException or System.Runtime.InteropServices.ExternalException)
        {
            TrayAvailabilityChanged(false);
            return false;
        }
    }

    private void TrayAvailabilityChanged(bool available)
    {
        if (_mainWindow == null || _exiting) return;
        _mainWindow.CanHideToTray = available;
        if (!available && !_mainWindow.IsVisible)
        {
            // If Explorer cannot restore the icon, provide a visible way to exit.
            _mainWindow.ShowActivated = false;
            _mainWindow.Show();
            _mainWindow.ShowActivated = true;
        }
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null || _exiting) return;
        _mainWindow.ShowInTaskbar = false;
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Show();
        NativeMethods.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(_mainWindow).EnsureHandle());
        _mainWindow.Activate();
        _mainWindow.Topmost = true;
        _mainWindow.Topmost = false;
    }

    private void ToggleEnabled()
    {
        if (_exiting) return;
        _settings.ReleaseToClickEnabled = !_settings.ReleaseToClickEnabled;
        OnSettingsChanged(_settings);
        _mainWindow?.RefreshUI();
    }

    private void OnSettingsChanged(LiftClickSettings updated)
    {
        if (_exiting) return;
        _settings = updated;
        _settings.Save();
        _monitor?.UpdateSettings(_settings);
        _trayIcon?.Update(_settings.ReleaseToClickEnabled);
    }

    private void ExitApp()
    {
        if (_exiting) return;
        StopServices();
        try { _holdIndicator?.Close(); }
        finally
        {
            try { _mainWindow?.ForceClose(); }
            finally { Shutdown(); }
        }
    }

    private void StopServices()
    {
        if (_exiting) return;
        _exiting = true;
        _wakeEvent?.Set();
        if (_mainWindow != null)
        {
            _mainWindow.VerifyTray = null;
            _mainWindow.QuitRequested -= ExitApp;
            _mainWindow.SettingsChanged -= OnSettingsChanged;
        }
        _monitor?.Dispose();
        _trayIcon?.Dispose();
        if (_wakeListener == null || _wakeListener.Join(500))
            _wakeEvent?.Dispose();
        if (_singleInstanceMutex != null)
        {
            _singleInstanceMutex.ReleaseMutex();
            _singleInstanceMutex.Dispose();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        StopServices();
        base.OnExit(e);
    }
}
