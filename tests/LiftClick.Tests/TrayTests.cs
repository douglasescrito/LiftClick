using System.Windows.Threading;
using LiftClick.Core;
using LiftClick.UI;
using Xunit;
using Wpf = System.Windows;

namespace LiftClick.Tests;

// The panel's static WPF brushes must be shared only on their owning dispatcher.
public sealed class PanelTestThread : IAsyncLifetime
{
    private readonly TaskCompletionSource<Dispatcher> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task InitializeAsync()
    {
        var thread = new Thread(() =>
        {
            _ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
            _finished.SetResult();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await _ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    internal async Task RunAsync(Action test)
    {
        var dispatcher = await _ready.Task;
        await dispatcher.InvokeAsync(test).Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    public async Task DisposeAsync()
    {
        var dispatcher = await _ready.Task;
        dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
        await _finished.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
}

public sealed partial class PointerPanelTests
{
    private const uint Add = 0, Modify = 1, Delete = 2, SetVersion = 4;

    private static MainWindow CreateTestWindow() => new(new LiftClickSettings(), monitor: null)
    {
        ShowActivated = false,
        ShowInTaskbar = false,
        Opacity = 0,
        WindowStartupLocation = Wpf.WindowStartupLocation.Manual,
        Left = -32000,
        Top = -32000
    };

    [Fact]
    public Task ClosingRequiresAnAccessibleTrayAndSupportsReopening() => _thread.RunAsync(() =>
    {
        var panel = CreateTestWindow();
        try
        {
            bool available = false;
            int exits = 0;
            int closed = 0;
            panel.QuitRequested += () => exits++;
            panel.Closed += (_, _) => closed++;
            var shell = new List<uint>();
            using var tray = new TrayIcon(panel, true, panel.Show, () => { }, () => exits++,
                value => panel.CanHideToTray = value, operation =>
                {
                    shell.Add(operation);
                    return available;
                });
            panel.VerifyTray = tray.EnsureRegistered;
            panel.Show();
            Assert.False(tray.EnsureRegistered());
            Assert.Equal(new[] { Add, Modify }, shell);
            panel.Close();
            Assert.True(panel.IsVisible);
            Assert.False(panel.CanHideToTray);
            Assert.Equal(Wpf.Visibility.Visible, panel.TrayUnavailableNotice.Visibility);
            Assert.Contains("Quit", panel.TrayUnavailableNotice.Text);

            available = true;
            shell.Clear();
            panel.Close();
            Assert.Equal(new[] { Add, SetVersion }, shell);
            Assert.False(panel.IsVisible);
            Assert.True(panel.CanHideToTray);
            Assert.Equal(Wpf.Visibility.Collapsed, panel.TrayUnavailableNotice.Visibility);
            panel.Show();
            Assert.True(panel.IsVisible);

            // A previous success must not hide the window if the icon has since vanished.
            available = false;
            panel.Close();
            Assert.True(panel.IsVisible);
            Assert.False(panel.CanHideToTray);
            Assert.Equal(0, exits);
            Assert.Equal(0, closed);
        }
        finally { panel.ForceClose(); }
    });

    [Fact]
    public Task RecreatedTaskbarRestoresTheIconAndQuitRemovesItOnce() => _thread.RunAsync(() =>
    {
        var panel = CreateTestWindow();
        try
        {
            int exits = 0;
            var shell = new List<uint>();
            using var tray = new TrayIcon(panel, true, panel.Show, () => { }, () => exits++,
                value => panel.CanHideToTray = value, operation =>
                {
                    shell.Add(operation);
                    return true;
                });
            Assert.True(tray.EnsureRegistered());
            tray.Update(false);
            Assert.Equal(new[] { Add, SetVersion, Modify }, shell);
            shell.Clear();
            tray.TaskbarRecreated();
            Assert.Equal(new[] { Add, SetVersion }, shell);
            Assert.True(panel.CanHideToTray);
            Assert.Equal("Quit LiftClick", tray.QuitItem.Text);
            tray.QuitItem.PerformClick();
            Assert.Equal(1, exits);

            tray.Dispose();
            tray.Dispose();
            tray.TaskbarRecreated();
            Assert.False(tray.EnsureRegistered());
            Assert.Equal(new[] { Add, SetVersion, Delete }, shell);
        }
        finally { panel.ForceClose(); }
    });

    [Fact]
    public Task NeverUsesTaskbarAndMinimizingHidesStraightToTrayOrWarns() => _thread.RunAsync(() =>
    {
        var panel = new MainWindow(new LiftClickSettings(), monitor: null)
        {
            ShowActivated = false,
            Opacity = 0,
            WindowStartupLocation = Wpf.WindowStartupLocation.Manual,
            Left = -32000,
            Top = -32000
        };
        try
        {
            Assert.False(panel.ShowInTaskbar);
            Assert.StartsWith("v", panel.VersionText.Text);
            Assert.Equal(MainWindow.AppVersionLabel, panel.VersionText.Text);

            bool available = true;
            int exits = 0;
            panel.QuitRequested += () => exits++;
            panel.VerifyTray = () => available;

            panel.Show();
            nint hwnd = new System.Windows.Interop.WindowInteropHelper(panel).EnsureHandle();
            Assert.True(panel.IsVisible);
            Assert.True(IsWindowVisible(hwnd));
            Assert.False(panel.ShowInTaskbar);

            // Real Win32 Minimize button command (WM_SYSCOMMAND / SC_MINIMIZE) intercepts cleanly before minimizing.
            SendMessageW(hwnd, 0x0112, 0xF020, 0);
            Assert.False(panel.IsVisible);
            Assert.False(IsWindowVisible(hwnd));
            Assert.Equal(Wpf.WindowState.Normal, panel.WindowState);
            Assert.False(panel.ShowInTaskbar);
            Assert.Equal(0, exits);

            // Programmatic minimize with tray available hides straight to tray too.
            panel.Show();
            panel.WindowState = Wpf.WindowState.Minimized;
            Assert.False(panel.IsVisible);
            Assert.False(IsWindowVisible(hwnd));
            Assert.False(panel.ShowInTaskbar);
            Assert.Equal(0, exits);

            // Minimizing without tray keeps the window visible, restores Normal, and displays the notice.
            available = false;
            panel.WindowState = Wpf.WindowState.Normal;
            panel.Show();
            SendMessageW(hwnd, 0x0112, 0xF020, 0);
            Assert.True(panel.IsVisible);
            Assert.True(IsWindowVisible(hwnd));
            Assert.Equal(Wpf.WindowState.Normal, panel.WindowState);
            Assert.Equal(Wpf.Visibility.Visible, panel.TrayUnavailableNotice.Visibility);
            Assert.False(panel.ShowInTaskbar);
            Assert.Equal(0, exits);
        }
        finally { panel.ForceClose(); }
    });

    [Fact]
    public void TrayPromotionMatchesCurrentExecutableAndRespectsExplicitOptOut()
    {
        const string distExe = @"C:\Users\dougl\Desktop\SISTEMAS\LiftClick\dist\LiftClick.exe";
        const string qaExe = @"C:\Users\dougl\Desktop\SISTEMAS\LiftClick\bin\qa-1.3.0\publish\LiftClick.exe";
        const string msixReg = @"{6D809377-6AF0-444B-8957-A3773F02200E}\WindowsApps\LiftClick.LiftClick_1.3.0.0_x64__abc\LiftClick.exe";
        const string msixExe = @"C:\Program Files\WindowsApps\LiftClick.LiftClick_1.3.0.0_x64__abc\LiftClick.exe";

        Assert.True(TrayIcon.MatchesExecutablePath(distExe.ToUpperInvariant(), distExe));
        Assert.False(TrayIcon.MatchesExecutablePath(qaExe, distExe));
        Assert.True(TrayIcon.MatchesExecutablePath(msixReg, msixExe));
        Assert.False(TrayIcon.MatchesExecutablePath(@"C:\Users\dougl\Desktop\SISTEMAS\MyTools\dist\MyTools.exe", distExe));
        Assert.False(TrayIcon.MatchesExecutablePath(null, distExe));
        Assert.False(TrayIcon.MatchesExecutablePath("", distExe));
        Assert.False(TrayIcon.MatchesExecutablePath(distExe, null));
        Assert.False(TrayIcon.MatchesExecutablePath(distExe, ""));

        Assert.True(TrayIcon.ShouldPromoteValue(null, force: false));
        Assert.False(TrayIcon.ShouldPromoteValue(1, force: false));
        Assert.False(TrayIcon.ShouldPromoteValue(0, force: false));
        Assert.True(TrayIcon.ShouldPromoteValue(0, force: true));
        Assert.False(TrayIcon.ShouldPromoteValue(1, force: true));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint SendMessageW(nint hwnd, int msg, nint wParam, nint lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool IsWindowVisible(nint hwnd);
}
