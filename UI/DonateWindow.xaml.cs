using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using LiftClick.Core;

namespace LiftClick.UI;

public partial class DonateWindow : Window
{
    public const string PixKey = "10822582708";
    public const string PayPalUrl = "https://www.paypal.com/qrcodes/p2pqrc/LVL7S46NRSK28";

    private readonly DispatcherTimer _resetTimer;

    public DonateWindow()
    {
        InitializeComponent();
        PixKeyBox.Text = PixKey;

        _resetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _resetTimer.Tick += (_, _) =>
        {
            _resetTimer.Stop();
            CopyPixButton.Content = "Copy Pix key";
        };

        SourceInitialized += (_, _) =>
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.EnableDarkTitleBar(hwnd);
        };

        Closed += (_, _) => _resetTimer.Stop();
    }

    private void CopyPixButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(PixKey);
            CopyPixButton.Content = "Copied!";
            _resetTimer.Stop();
            _resetTimer.Start();
        }
        catch { }
    }

    private void OpenPayPalButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(PayPalUrl) { UseShellExecute = true });
        }
        catch { }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
