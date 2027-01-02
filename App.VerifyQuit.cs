using System.Windows;
using System.Windows.Threading;
using LiftClick.UI;
using WpfButton = System.Windows.Controls.Button;

namespace LiftClick;

public partial class App
{
    // Isolated smoke test for the published EXE. No saved settings, global hotkeys,
    // input monitor or interaction with an existing instance.
    private void VerifyQuit(bool fromMenu)
    {
        _settings.ReleaseToClickEnabled = false;
        var panel = new MainWindow(_settings, null)
        {
            ShowActivated = false, ShowInTaskbar = false, Opacity = 0,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000
        };
        ShowPanel(panel);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (_trayIcon == null || !panel.CanHideToTray) { Shutdown(10); return; }
            panel.Close();
            if (panel.IsVisible || _exiting) { Shutdown(11); return; }
            _trayIcon.TaskbarRecreated();
            if (!panel.CanHideToTray) { Shutdown(12); return; }
            panel.Show();
            if (!panel.IsVisible || !panel.QuitButton.IsVisible) { Shutdown(13); return; }
            if (fromMenu) _trayIcon.QuitItem.PerformClick();
            else panel.QuitButton.RaiseEvent(new RoutedEventArgs(WpfButton.ClickEvent));
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                if (!_exiting || panel.IsVisible) Shutdown(14);
            }));
        }));
    }
}
