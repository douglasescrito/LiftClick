using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Drawing = System.Drawing;

namespace LiftClick.Core;

/// <summary>
/// 100% Raw Input Precision Touchpad monitor (zero WH_MOUSE_LL / WH_KEYBOARD_LL hooks):
/// - Instant 0 ms Release-to-Click
/// - Smooth pointer speed multiplier
/// </summary>
internal sealed class TouchpadRawMonitor : IDisposable
{
    private sealed class DeviceInfo : IDisposable
    {
        public IntPtr PreparsedData;
        public ushort[] FingerCollections = Array.Empty<ushort>();
        public bool HasConfidenceCap;

        public void Dispose()
        {
            if (PreparsedData != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(PreparsedData);
                PreparsedData = IntPtr.Zero;
            }
        }
    }

    private sealed class HiddenWindow : NativeWindow
    {
        private readonly TouchpadRawMonitor _owner;
        public HiddenWindow(TouchpadRawMonitor owner) => _owner = owner;

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case NativeMethods.WM_INPUT:
                    _owner.HandleRawInput(m.LParam);
                    return;
                case NativeMethods.WM_INPUT_DEVICE_CHANGE:
                    _owner.ClearDeviceCache();
                    break;
                case NativeMethods.WM_HOTKEY:
                    if (m.WParam.ToInt32() == 1)
                        _owner.ToggleHotkeyPressed?.Invoke();
                    return;
            }
            base.WndProc(ref m);
        }
    }

    private readonly LiftClickEngine _engine = new();
    private readonly Dictionary<IntPtr, DeviceInfo> _devices = new();
    private readonly Thread _thread;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private volatile LiftClickSettings _settings;
    private volatile bool _stopRequested;
    private IntPtr _rawBuffer;
    private uint _rawBufferSize;
    private HiddenWindow? _window;

    private int _remainingContacts;
    private int _frameTips;
    private bool _frameAnyConfident;

    private bool _hasPrevCursor;
    private Drawing.Point _prevCursor;
    private double _remX, _remY;

    public bool TouchpadDetected { get; private set; }
    public string TouchpadLabel { get; private set; } = "Touch your touchpad to connect";

    public event Action<string>? TouchpadConnected;
    public event Action? ToggleHotkeyPressed;

    public TouchpadRawMonitor(LiftClickSettings settings)
    {
        _settings = settings.Clone();
        _thread = new Thread(ThreadMain)
        {
            IsBackground = true,
            Name = "LiftClick-RawInput",
            Priority = ThreadPriority.AboveNormal
        };
        _thread.Start();
    }

    public void UpdateSettings(LiftClickSettings settings) => _settings = settings.Clone();

    private void ThreadMain()
    {
        _window = new HiddenWindow(this);
        _window.CreateHandle(new CreateParams { Caption = "LiftClickRawInputHost" });

        var devices = new[]
        {
            new NativeMethods.RAWINPUTDEVICE
            {
                usUsagePage = NativeMethods.HID_USAGE_PAGE_DIGITIZER,
                usUsage = NativeMethods.HID_USAGE_DIGITIZER_TOUCH_PAD,
                dwFlags = NativeMethods.RIDEV_INPUTSINK | NativeMethods.RIDEV_DEVNOTIFY,
                hwndTarget = _window.Handle
            }
        };

        NativeMethods.RegisterRawInputDevices(devices, (uint)devices.Length, (uint)Marshal.SizeOf<NativeMethods.RAWINPUTDEVICE>());
        NativeMethods.RegisterHotKey(_window.Handle, 1, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, NativeMethods.VK_P);

        using var speedTimer = new System.Windows.Forms.Timer { Interval = 8 };
        speedTimer.Tick += (_, _) => OnSpeedTick();
        speedTimer.Start();

        Application.Run();

        speedTimer.Stop();
        NativeMethods.UnregisterHotKey(_window.Handle, 1);
        _window.DestroyHandle();
        ClearDeviceCache();
        if (_rawBuffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_rawBuffer);
            _rawBuffer = IntPtr.Zero;
        }
    }

    private void OnSpeedTick()
    {
        if (_stopRequested)
        {
            Application.ExitThread();
            return;
        }

        double mult = _settings.PointerSpeed;
        if (mult <= 1.01)
        {
            _hasPrevCursor = false;
            _remX = 0;
            _remY = 0;
            return;
        }

        if (!NativeMethods.GetCursorPos(out var pt)) return;
        var current = new Drawing.Point(pt.X, pt.Y);

        if (!_hasPrevCursor)
        {
            _prevCursor = current;
            _hasPrevCursor = true;
            return;
        }

        int dx = current.X - _prevCursor.X;
        int dy = current.Y - _prevCursor.Y;

        if (dx == 0 && dy == 0) return;

        if (Math.Abs(dx) > 220 || Math.Abs(dy) > 220)
        {
            _prevCursor = current;
            _remX = 0;
            _remY = 0;
            return;
        }

        double extraX = dx * (mult - 1.0) + _remX;
        double extraY = dy * (mult - 1.0) + _remY;
        int boostX = (int)Math.Truncate(extraX);
        int boostY = (int)Math.Truncate(extraY);
        _remX = extraX - boostX;
        _remY = extraY - boostY;

        if (boostX != 0 || boostY != 0)
        {
            var bounds = SystemInformation.VirtualScreen;
            int nx = Math.Clamp(current.X + boostX, bounds.Left, bounds.Right - 1);
            int ny = Math.Clamp(current.Y + boostY, bounds.Top, bounds.Bottom - 1);
            NativeMethods.SetCursorPos(nx, ny);
            _prevCursor = new Drawing.Point(nx, ny);
        }
        else
        {
            _prevCursor = current;
        }
    }

    private void HandleRawInput(IntPtr hRawInput)
    {
        uint size = 0;
        uint headerSize = (uint)Marshal.SizeOf<NativeMethods.RAWINPUTHEADER>();
        if (NativeMethods.GetRawInputData(hRawInput, NativeMethods.RID_INPUT, IntPtr.Zero, ref size, headerSize) != 0 || size == 0)
            return;

        if (size > _rawBufferSize)
        {
            if (_rawBuffer != IntPtr.Zero) Marshal.FreeHGlobal(_rawBuffer);
            _rawBuffer = Marshal.AllocHGlobal((int)size);
            _rawBufferSize = size;
        }

        if (NativeMethods.GetRawInputData(hRawInput, NativeMethods.RID_INPUT, _rawBuffer, ref size, headerSize) != size)
            return;

        var header = Marshal.PtrToStructure<NativeMethods.RAWINPUTHEADER>(_rawBuffer);
        if (header.dwType != NativeMethods.RIM_TYPEHID) return;

        var dev = GetOrCreateDevice(header.hDevice);
        if (dev is null || dev.FingerCollections.Length == 0) return;

        if (!TouchpadDetected)
        {
            TouchpadDetected = true;
            TouchpadLabel = $"Precision Touchpad ready ({dev.FingerCollections.Length}-finger)";
            TouchpadConnected?.Invoke(TouchpadLabel);
        }

        var hid = Marshal.PtrToStructure<NativeMethods.RAWHID>(IntPtr.Add(_rawBuffer, (int)headerSize));
        int dataOffset = (int)headerSize + Marshal.SizeOf<NativeMethods.RAWHID>();
        int reportLen = (int)hid.dwSizeHid;
        int reportCount = (int)hid.dwCount;
        long nowMs = _clock.ElapsedMilliseconds;

        for (int r = 0; r < reportCount; r++)
        {
            IntPtr reportPtr = IntPtr.Add(_rawBuffer, dataOffset + r * reportLen);
            ParseReport(dev, reportPtr, (uint)reportLen, nowMs);
        }
    }

    private void ParseReport(DeviceInfo dev, IntPtr reportPtr, uint reportLen, long nowMs)
    {
        if (NativeMethods.HidP_GetUsageValue(0, NativeMethods.HID_USAGE_PAGE_DIGITIZER, 0, NativeMethods.HID_USAGE_DIGITIZER_CONTACT_COUNT, out uint contactCount, dev.PreparsedData, reportPtr, reportLen) == NativeMethods.HIDP_STATUS_SUCCESS && contactCount > 0)
        {
            _remainingContacts = (int)contactCount;
            _frameTips = 0;
            _frameAnyConfident = false;
        }

        ushort[] btnBuf = new ushort[8];
        uint btnLen = (uint)btnBuf.Length;
        bool physBtn = false;
        if (NativeMethods.HidP_GetUsages(0, NativeMethods.HID_USAGE_PAGE_BUTTON, 0, btnBuf, ref btnLen, dev.PreparsedData, reportPtr, reportLen) == NativeMethods.HIDP_STATUS_SUCCESS)
        {
            for (int i = 0; i < btnLen; i++)
                if (btnBuf[i] == NativeMethods.HID_USAGE_BUTTON_1) { physBtn = true; break; }
        }

        ushort[] usageBuf = new ushort[16];
        foreach (ushort col in dev.FingerCollections)
        {
            uint uLen = (uint)usageBuf.Length;
            if (NativeMethods.HidP_GetUsages(0, NativeMethods.HID_USAGE_PAGE_DIGITIZER, col, usageBuf, ref uLen, dev.PreparsedData, reportPtr, reportLen) != NativeMethods.HIDP_STATUS_SUCCESS)
                continue;

            bool tip = false;
            bool conf = false;
            for (int i = 0; i < uLen; i++)
            {
                if (usageBuf[i] == NativeMethods.HID_USAGE_DIGITIZER_TIP_SWITCH) tip = true;
                else if (usageBuf[i] == NativeMethods.HID_USAGE_DIGITIZER_CONFIDENCE) conf = true;
            }

            if (tip)
            {
                _frameTips++;
                if (conf) _frameAnyConfident = true;
            }
            if (_remainingContacts > 0) _remainingContacts--;
        }

        if (_remainingContacts <= 0)
        {
            int fingers = _frameTips;
            bool anyConfident = !dev.HasConfidenceCap || _frameAnyConfident;
            _frameTips = 0;
            _frameAnyConfident = false;

            if (_settings.ReleaseToClickEnabled && NativeMethods.GetCursorPos(out var cur))
            {
                var decision = _engine.ProcessFrame(nowMs, fingers, anyConfident, physBtn, new Drawing.Point(cur.X, cur.Y));
                if (decision.ShouldClick)
                {
                    bool snapCursor = decision.X != cur.X || decision.Y != cur.Y;
                    NativeMethods.SendLeftClickAt(decision.X, decision.Y, snapCursor);
                    _prevCursor = new Drawing.Point(decision.X, decision.Y);
                }
            }
        }
    }

    private DeviceInfo? GetOrCreateDevice(IntPtr hDevice)
    {
        if (_devices.TryGetValue(hDevice, out var cached)) return cached;

        uint ppSize = 0;
        if (NativeMethods.GetRawInputDeviceInfo(hDevice, NativeMethods.RIDI_PREPARSEDDATA, IntPtr.Zero, ref ppSize) != 0 || ppSize == 0)
            return null;

        IntPtr pp = Marshal.AllocHGlobal((int)ppSize);
        if (NativeMethods.GetRawInputDeviceInfo(hDevice, NativeMethods.RIDI_PREPARSEDDATA, pp, ref ppSize) == uint.MaxValue)
        {
            Marshal.FreeHGlobal(pp);
            return null;
        }

        if (NativeMethods.HidP_GetCaps(pp, out var caps) != NativeMethods.HIDP_STATUS_SUCCESS ||
            caps.UsagePage != NativeMethods.HID_USAGE_PAGE_DIGITIZER ||
            caps.Usage != NativeMethods.HID_USAGE_DIGITIZER_TOUCH_PAD)
        {
            Marshal.FreeHGlobal(pp);
            return null;
        }

        ushort valLen = caps.NumberInputValueCaps;
        var valCaps = new NativeMethods.HIDP_VALUE_CAPS[valLen];
        var collections = new HashSet<ushort>();

        if (valLen > 0 && NativeMethods.HidP_GetValueCaps(0, valCaps, ref valLen, pp) == NativeMethods.HIDP_STATUS_SUCCESS)
        {
            for (int i = 0; i < valLen; i++)
            {
                var vc = valCaps[i];
                if (vc.LinkCollection != 0 && vc.UsagePage == NativeMethods.HID_USAGE_PAGE_GENERIC &&
                    (vc.UsageMin == NativeMethods.HID_USAGE_GENERIC_X || vc.UsageMin == NativeMethods.HID_USAGE_GENERIC_Y))
                {
                    collections.Add(vc.LinkCollection);
                }
            }
        }

        bool hasConfidenceCap = false;
        ushort btnCapLen = caps.NumberInputButtonCaps;
        if (btnCapLen > 0)
        {
            var btnCaps = new NativeMethods.HIDP_BUTTON_CAPS[btnCapLen];
            if (NativeMethods.HidP_GetButtonCaps(0, btnCaps, ref btnCapLen, pp) == NativeMethods.HIDP_STATUS_SUCCESS)
            {
                for (int i = 0; i < btnCapLen; i++)
                {
                    var bc = btnCaps[i];
                    if (bc.LinkCollection != 0 && bc.UsagePage == NativeMethods.HID_USAGE_PAGE_DIGITIZER &&
                        (bc.IsRange
                            ? bc.UsageMin <= NativeMethods.HID_USAGE_DIGITIZER_CONFIDENCE && NativeMethods.HID_USAGE_DIGITIZER_CONFIDENCE <= bc.UsageMax
                            : bc.UsageMin == NativeMethods.HID_USAGE_DIGITIZER_CONFIDENCE))
                    {
                        hasConfidenceCap = true;
                        break;
                    }
                }
            }
        }

        var info = new DeviceInfo
        {
            PreparsedData = pp,
            FingerCollections = collections.OrderBy(c => c).ToArray(),
            HasConfidenceCap = hasConfidenceCap
        };
        _devices[hDevice] = info;
        return info;
    }

    private void ClearDeviceCache()
    {
        foreach (var d in _devices.Values) d.Dispose();
        _devices.Clear();
    }

    public void Dispose()
    {
        _stopRequested = true;
        if (_thread.IsAlive) _thread.Join(500);
    }
}
