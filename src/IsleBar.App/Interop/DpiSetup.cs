using static IsleBar.App.Interop.NativeMethods;

namespace IsleBar.App.Interop;

/// <summary>
/// DPI mode. **Attaching to the taskbar requires PER_MONITOR_AWARE_V2, the same as Explorer** —
/// otherwise SetParent is silently refused (lost a lot of time on this on 09-29).
/// app.manifest already sets it, but at startup we check and log that it actually took effect.
/// </summary>
internal static class DpiSetup
{
    /// <summary>Awareness value for PER_MONITOR_AWARE_V2.</summary>
    private const int AwarenessPerMonitorAwareV2 = 3;

    /// <summary>Display scale (1.0 = 100%, 2.0 = 200%).</summary>
    public static double Scale { get; private set; } = 1.0;

    /// <summary>
    /// Does nothing if the manifest already set it (in that case this call failing is expected).
    /// Reads the actual mode into <see cref="IsCorrect"/>.
    /// </summary>
    public static void Ensure()
    {
        SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        // The taskbar's own scale, not the system's: the system DPI is fixed at sign-in, so after the display scale changed (or
        // the laptop was docked to a screen with another scale) the bar the watchdog relaunched for it read the old value again
        // and stayed the wrong size until sign-out (review 11-03).
        var taskbar = FindWindow("Shell_TrayWnd", null);
        var dpi = taskbar == IntPtr.Zero ? 0 : GetDpiForWindow(taskbar);
        Scale = (dpi == 0 ? GetDpiForSystem() : dpi) / 96.0;
        IsCorrect = CurrentAwareness() == AwarenessPerMonitorAwareV2;
    }

    /// <summary>Lays out for another scale from now on: what the content is drawn at (see MainWindow.FitToContent).</summary>
    public static void Use(double scale) => Scale = scale;

    /// <summary>The scale everything is laid out with, as a DPI value.</summary>
    public static uint LaidOutDpi => (uint)Math.Round(Scale * 96);

    /// <summary>The scale of the screen <paramref name="window"/> is on (0 if it can't be read).</summary>
    public static double ScreenScaleOf(IntPtr window)
        => GetDpiForMonitor(MonitorFromWindow(window, 2 /* MONITOR_DEFAULTTONEAREST */), 0 /* MDT_EFFECTIVE_DPI */, out var dpi, out _) == 0
            ? dpi / 96.0
            : 0;

    /// <summary>Whether the DPI mode matches Explorer. If false, we cannot attach to the taskbar.</summary>
    public static bool IsCorrect { get; private set; }

    public static int CurrentAwareness() => GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext());

    /// <summary>Pixels multiplied by the scale. Same as the Python version's <c>px()</c>.</summary>
    public static int Px(double value) => (int)(value * Scale);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [System.Runtime.InteropServices.DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
}
