using System.Runtime.InteropServices;
using IsleBar.Core.Ui;

namespace IsleBar.App.Interop;

/// <summary>Whether the pill can be seen at its spot on the screen (see <see cref="PillRest"/>).</summary>
internal sealed partial class PillSight : IDisposable
{
    private readonly PowerCallback _callback;   // Windows calls it for as long as we're registered — it must not be collected
    private IntPtr _registration;
    private volatile bool _displayOff;

    public PillSight()
    {
        _callback = OnPower;
        try
        {
            var subscribe = new Subscription { Callback = Marshal.GetFunctionPointerForDelegate(_callback) };
            var display = SessionDisplayStatus;
            if (PowerSettingRegisterNotification(ref display, DeviceNotifyCallback, ref subscribe, out _registration) != 0)
            {
                _registration = IntPtr.Zero;   // never told: the display counts as on
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            _registration = IntPtr.Zero;
        }
    }

    /// <summary>Whether someone in front of the screen could see <paramref name="pill"/>, whose middle is at the given point.</summary>
    public bool InSight(IntPtr pill, int centerX, int centerY)
    {
        if (_displayOff)
        {
            return false;
        }

        var point = new NativeMethods.POINT { X = centerX, Y = centerY };
        var monitor = MonitorFromPoint(point, 0);
        if (monitor == IntPtr.Zero)
        {
            return false;   // an auto-hide taskbar that has slid off the screen
        }

        var hit = NativeMethods.WindowFromPoint(point);
        if (hit == IntPtr.Zero || hit == pill || NativeMethods.IsChild(pill, hit))
        {
            return true;
        }

        var root = NativeMethods.GetAncestor(hit, 2 /* GA_ROOT */);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!NativeMethods.GetWindowRect(root, out var window) || !GetMonitorInfo(monitor, ref info))
        {
            return true;
        }

        return !PillRest.Covers(
            new ScreenRect(window.Left, window.Top, window.Right, window.Bottom),
            new ScreenRect(info.Monitor.Left, info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom),
            seeThrough: ((uint)NativeMethods.GetWindowLong(root, NativeMethods.GWL_EXSTYLE) & (NativeMethods.WS_EX_LAYERED | ClickThrough)) != 0);
    }

    private uint OnPower(IntPtr context, uint type, IntPtr setting)
    {
        // POWERBROADCAST_SETTING: a GUID, the length of the data, the data — 0 = off, 1 = on, 2 = dimmed
        if (type == PowerSettingChange && setting != IntPtr.Zero && Marshal.ReadInt32(setting, 16) >= 4)
        {
            _displayOff = Marshal.ReadInt32(setting, 20) == 0;
        }

        return 0;
    }

    public void Dispose()
    {
        var registration = Interlocked.Exchange(ref _registration, IntPtr.Zero);
        if (registration != IntPtr.Zero)
        {
            _ = PowerSettingUnregisterNotification(registration);   // waits for a call in progress
        }

        GC.KeepAlive(_callback);
    }

    private const uint DeviceNotifyCallback = 2;
    private const uint PowerSettingChange = 0x8013;
    private const uint ClickThrough = 0x20;   // WS_EX_TRANSPARENT

    // The display of this session. The console's display state is the PC's own monitor: with that off, the pill seen over Remote
    // Desktop stood still (review 12-25).
    private static readonly Guid SessionDisplayStatus = new("2b84c20e-ad23-4ddf-93db-05ffbd7efca5");

    private delegate uint PowerCallback(IntPtr context, uint type, IntPtr setting);

    [StructLayout(LayoutKind.Sequential)]
    private struct Subscription
    {
        public IntPtr Callback;
        public IntPtr Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeMethods.RECT Monitor;
        public NativeMethods.RECT Work;
        public uint Flags;
    }

    [DllImport("powrprof.dll")]
    private static extern uint PowerSettingRegisterNotification(ref Guid setting, uint flags, ref Subscription recipient, out IntPtr registration);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSettingUnregisterNotification(IntPtr registration);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativeMethods.POINT point, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
