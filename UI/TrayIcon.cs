using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace LiftClick.UI;

/// <summary>Uses the panel's persistent HWND, even when the panel is hidden.</summary>
internal sealed class TrayIcon : IDisposable
{
    private const uint Add = 0, Modify = 1, Delete = 2, SetVersion = 4;
    private const uint Message = 1, IconFlag = 2, Tip = 4, ShowTip = 128;
    private const int Callback = 0x8000 + 121;
    private const int Select = 0x400, KeySelect = 0x401, Context = 0x7B;
    private const int LeftUp = 0x202, LeftDoubleClick = 0x203, RightUp = 0x205;
    private const uint IconId = 1;
    private readonly int _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    private readonly HwndSource _source;
    private readonly Icon _image;
    private readonly Action _open;
    private readonly Action<bool> _availabilityChanged;
    private readonly DispatcherTimer _retry;
    private readonly Forms.ContextMenuStrip _menu = new();
    private readonly Forms.ToolStripMenuItem _toggle;
    private readonly Func<uint, bool>? _testShell;
    private bool _registered, _version4, _disposed;
    internal Forms.ToolStripItem QuitItem { get; }

    internal TrayIcon(MainWindow window, bool enabled, Action open, Action toggle, Action quit,
        Action<bool> availabilityChanged, Func<uint, bool>? testShell = null)
    {
        _testShell = testShell;
        _open = open;
        _availabilityChanged = availabilityChanged;
        nint hwnd = new WindowInteropHelper(window).EnsureHandle();
        _source = HwndSource.FromHwnd(hwnd) ?? throw new InvalidOperationException("Missing panel window.");
        _image = LoadIcon();
        _menu.Items.Add("Open LiftClick", null, (_, _) => open());
        _toggle = new Forms.ToolStripMenuItem("Release to Click (Ctrl+Alt+P)") { Checked = enabled };
        _toggle.Click += (_, _) => toggle();
        _menu.Items.Add(_toggle);
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _menu.Items.Add("Pin icon next to clock", null, (_, _) => PromoteNextToClock(force: true));
        QuitItem = _menu.Items.Add("Quit LiftClick", null, (_, _) => quit());
        _retry = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        _retry.Tick += Retry;
        _source.AddHook(WindowMessage);
    }

    private static Icon LoadIcon()
    {
        try
        {
            using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("LiftClick.TrayIcon.ico");
            if (stream != null) return new Icon(stream, Forms.SystemInformation.SmallIconSize);
        }
        catch (Exception e) when (e is ArgumentException or System.IO.IOException or ExternalException) { }
        return (Icon)SystemIcons.Application.Clone();
    }

    internal void Update(bool enabled)
    {
        if (_disposed || _toggle.Checked == enabled) return;
        _toggle.Checked = enabled;
        EnsureRegistered();
    }

    internal bool EnsureRegistered()
    {
        if (_disposed || _source.IsDisposed) return false;
        // Visible=true alone cannot tell us whether Explorer accepted the icon.
        if (_registered && Notify(Modify)) return true;
        _registered = Notify(Add) || Notify(Modify);
        if (_registered)
        {
            _version4 = Notify(SetVersion);
            _retry.Stop();
        }
        else _retry.Start();
        _availabilityChanged(_registered);
        return _registered;
    }

    private void Retry(object? sender, EventArgs e) => EnsureRegistered();

    internal void TaskbarRecreated()
    {
        if (_disposed) return;
        _registered = false;
        EnsureRegistered();
        if (_registered && _testShell == null) PromoteNextToClock(force: false);
    }

    internal static bool MatchesExecutablePath(string? registryPath, string? currentExePath)
    {
        if (string.IsNullOrWhiteSpace(registryPath) || string.IsNullOrWhiteSpace(currentExePath))
            return false;
        if (string.Equals(registryPath, currentExePath, StringComparison.OrdinalIgnoreCase))
            return true;
        if (registryPath.StartsWith('{'))
        {
            int close = registryPath.IndexOf('}');
            if (close > 1 && close + 1 < registryPath.Length && registryPath[close + 1] == '\\')
            {
                string suffix = registryPath[(close + 1)..];
                return currentExePath.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
            }
        }
        return false;
    }

    internal static bool ShouldPromoteValue(object? currentValue, bool force)
    {
        if (currentValue is int val && val == 1) return false;
        if (force) return true;
        return currentValue is null;
    }

    internal static int PromoteNextToClock(bool force = false)
    {
        string? currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe)) return 0;

        int updated = 0;
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings", writable: false);
            if (root is null) return 0;

            foreach (string subName in root.GetSubKeyNames())
            {
                try
                {
                    using var sub = Registry.CurrentUser.OpenSubKey($@"Control Panel\NotifyIconSettings\{subName}", writable: true);
                    if (sub is null) continue;
                    string? exe = sub.GetValue("ExecutablePath") as string;
                    if (!MatchesExecutablePath(exe, currentExe)) continue;
                    if (!ShouldPromoteValue(sub.GetValue("IsPromoted"), force)) continue;

                    sub.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                    updated++;
                }
                catch { }
            }
        }
        catch { }

        return updated;
    }

    private nint WindowMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (_disposed) return 0;
        if (_taskbarCreated != 0 && message == _taskbarCreated)
        {
            TaskbarRecreated();
            return 0;
        }
        if (message != Callback || !_registered) return 0;
        int id = _version4 ? (int)((lParam >> 16) & 0xffff) : (int)wParam;
        if (id != IconId) return 0;
        handled = true;
        int action = (int)lParam & 0xffff;
        if (_version4 ? action is Select or KeySelect or LeftDoubleClick : action is LeftUp or LeftDoubleClick)
        {
            SetForegroundWindow(hwnd);
            _open();
        }
        else if (_version4 ? action == Context : action == RightUp)
        {
            // A shell callback supplies physical coordinates, including on a left-hand monitor.
            var point = _version4
                ? new Point((short)(wParam & 0xffff), (short)((wParam >> 16) & 0xffff))
                : Forms.Cursor.Position;
            if (point == new Point(-1, -1)) point = Forms.Cursor.Position;
            SetForegroundWindow(hwnd);
            _menu.Show(point);
        }
        return 0;
    }

    private bool Notify(uint operation)
    {
        if (_testShell != null) return _testShell(operation);
        var data = new IconData
        {
            Size = (uint)Marshal.SizeOf<IconData>(),
            Window = _source.Handle,
            Id = IconId,
            Flags = Message | IconFlag | Tip | ShowTip,
            CallbackMessage = Callback,
            Icon = _image.Handle,
            Tooltip = _toggle.Checked
                ? $"LiftClick {MainWindow.AppVersionLabel} — Active"
                : $"LiftClick {MainWindow.AppVersionLabel} — Paused",
            Version = 4
        };
        return Shell_NotifyIconW(operation, ref data);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _retry.Stop();
        _retry.Tick -= Retry;
        if (!_source.IsDisposed)
        {
            Notify(Delete);
            _source.RemoveHook(WindowMessage);
        }
        _menu.Dispose();
        _image.Dispose();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, CallbackMessage;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tooltip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string? Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string? InfoTitle;
        public uint InfoFlags;
        public Guid Identity;
        public nint BalloonIcon;
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern bool Shell_NotifyIconW(uint operation, ref IconData data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegisterWindowMessageW(string name);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hwnd);
}
