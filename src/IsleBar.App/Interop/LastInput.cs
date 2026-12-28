using System.Runtime.InteropServices;

namespace IsleBar.App.Interop;

/// <summary>When the person last used the keyboard or the mouse, in any program.</summary>
internal static class LastInput
{
    /// <summary>How long ago that was. Very long if Windows doesn't say.</summary>
    public static TimeSpan Ago()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return GetLastInputInfo(ref info)
            ? TimeSpan.FromMilliseconds(Math.Max(0, unchecked(Environment.TickCount - (int)info.Time)))   // both wrap around after 49 days
            : TimeSpan.MaxValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);
}
