using System.Globalization;

namespace IsleBar.Core.Ui;

/// <summary>
/// The pill's border colours people can choose (done · needs an answer · warning · drop). A setting is "#RRGGBB", or empty for
/// the default — the colour that follows the light or dark theme, as before the choice existed.
/// </summary>
public static class BorderColors
{
    /// <summary>
    /// Ready-made colours: the Windows accent palette (Settings → Personalization → Colors), so they sit well next to the
    /// taskbar. Yellow, orange, red, pink, purple, blue, teal, green, grey.
    /// </summary>
    public static readonly IReadOnlyList<string> Presets =
        ["#FFB900", "#F7630C", "#E81123", "#E3008C", "#8764B8", "#0078D4", "#00B7C3", "#10893E", "#7A7574"];

    /// <summary>"#RRGGBB" (any case, spaces around allowed) → the colour. Anything else (empty = default) → false.</summary>
    public static bool TryParse(string? value, out Rgb color)
    {
        color = default;
        var text = value?.Trim();
        if (text is not { Length: 7 } || text[0] != '#'
            || !int.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
        {
            return false;
        }

        color = new Rgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    /// <summary>A stored setting: "#RRGGBB" in capitals, or empty (default) for anything that isn't a colour.</summary>
    public static string Normalize(string? value)
        => TryParse(value, out var c) ? Format(c) : "";

    public static string Format(Rgb color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
}
