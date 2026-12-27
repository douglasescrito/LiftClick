using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows;
using LiftClick.Core;
using LiftClick.UI;
using Forms = System.Windows.Forms;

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
    private Forms.NotifyIcon? _trayIcon;
    private Forms.ToolStripMenuItem? _trayToggleItem;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            try
            {
                using var existing = EventWaitHandle.OpenExisting(WakeEventName);
                existing.Set();
            }
            catch { }
            Shutdown();
            return;
        }

        _wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);
        _wakeListener = new Thread(() =>
        {
            while (!_exiting)
            {
                if (_wakeEvent.WaitOne(500) && !_exiting)
                    Dispatcher.BeginInvoke(ShowMainWindow);
            }
        }) { IsBackground = true, Name = "LiftClick-WakeListener" };
        _wakeListener.Start();

        _settings = LiftClickSettings.Load();
        try { _holdIndicator = new HoldIndicatorWindow(); } catch { }

        _monitor = new TouchpadRawMonitor(_settings);
        _monitor.ToggleHotkeyPressed += () => Dispatcher.BeginInvoke(ToggleEnabled);
        _monitor.VisualStateChanged += (state, pt) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                try { _holdIndicator?.UpdateState(state, pt); } catch { }
            });
        };

        _mainWindow = new MainWindow(_settings, _monitor);
        _mainWindow.SettingsChanged += OnSettingsChanged;
        _mainWindow.Show();

        SetupTrayIcon();
    }

    private void SetupTrayIcon()
    {
        try
        {
            Icon? appIcon = null;
            try
            {
                string exePath = Environment.ProcessPath ?? "";
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                    appIcon = Icon.ExtractAssociatedIcon(exePath);
            }
            catch { }

            _trayIcon = new Forms.NotifyIcon
            {
                Icon = appIcon ?? SystemIcons.Application,
                Visible = true,
                Text = BuildTooltip()
            };

            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open LiftClick", null, (_, _) => ShowMainWindow());

            _trayToggleItem = new Forms.ToolStripMenuItem("Release to Click (Ctrl+Alt+P)")
            {
                Checked = _settings.ReleaseToClickEnabled
            };
            _trayToggleItem.Click += (_, _) => ToggleEnabled();
            menu.Items.Add(_trayToggleItem);

            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit", null, (_, _) => ExitApp());

            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (_, _) => ShowMainWindow();
        }
        catch { }
    }

    private string BuildTooltip() =>
        _settings.ReleaseToClickEnabled ? "LiftClick — Active" : "LiftClick — Paused";

    private void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
        _mainWindow.Topmost = true;
        _mainWindow.Topmost = false;
    }

    private void ToggleEnabled()
    {
        _settings.ReleaseToClickEnabled = !_settings.ReleaseToClickEnabled;
        OnSettingsChanged(_settings);
        _mainWindow?.RefreshUI();
    }

    private void OnSettingsChanged(LiftClickSettings updated)
    {
        _settings = updated;
        _settings.Save();
        _monitor?.UpdateSettings(_settings);
        if (_trayIcon is not null) _trayIcon.Text = BuildTooltip();
        if (_trayToggleItem is not null) _trayToggleItem.Checked = _settings.ReleaseToClickEnabled;
    }

    private void ExitApp()
    {
        _exiting = true;
        _wakeEvent?.Set();

        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _monitor?.Dispose();
        try { _holdIndicator?.Close(); } catch { }
        _mainWindow?.ForceClose();
        _wakeEvent?.Dispose();
        _singleInstanceMutex?.Dispose();
        Shutdown();
    }
}
