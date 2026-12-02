using IsleBar.Core.Ui;
using Windows.UI;

namespace IsleBar.App.Interop;

/// <summary>
/// The pill's border colours: the theme default of each kind, or the colour chosen in settings ("#RRGGBB"). Shared by the bar and
/// the settings window, so the "default" swatch shows what the bar really draws.
/// </summary>
internal static class BorderDefaults
{
    /// <summary>Orange (warning) — the Windows warning color, visible on light and dark themes.</summary>
    public static Color Attention()
        => ThemeColors.FromSystem().Light
            ? Color.FromArgb(255, 0xC2, 0x6A, 0x00)
            : Color.FromArgb(255, 0xFC, 0xB0, 0x2F);

    /// <summary>Red (critical) — Windows' error red, for a system warning that needs action (low battery).</summary>
    public static Color Alarm()
        => ThemeColors.FromSystem().Light
            ? Color.FromArgb(255, 0xC4, 0x2B, 0x1C)
            : Color.FromArgb(255, 0xFF, 0x5F, 0x57);   // Windows' own dark-theme critical (FF99A4) read as pink on the pill (10-01)

    /// <summary>The chosen colour, or <paramref name="fallback"/> (the theme default) when none is chosen.</summary>
    public static Color Or(string? chosen, Color fallback)
        => BorderColors.TryParse(chosen, out var c) ? Color.FromArgb(255, c.R, c.G, c.B) : fallback;
}
