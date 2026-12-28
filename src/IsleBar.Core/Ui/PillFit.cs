namespace IsleBar.Core.Ui;

/// <summary>The size and place the pill's window has to take, in screen pixels.</summary>
/// <param name="Scale">The scale to lay out for from now on.</param>
/// <param name="Rescaled">Whether that is a new scale; if not, only the window's size had gone wrong.</param>
public readonly record struct PillFitting(double Scale, int X, int Y, int Width, int Height, bool Rescaled);

/// <summary>
/// Fits the pill's window to what is drawn in it while it is out of the taskbar. It is laid out once, for the scale it started with;
/// when the display scale changes just before or while someone types, WinUI draws the pill at the new scale in a window of the old
/// size, and the input box was cut off at the right (seen 12-25).
///
/// <para>The steps of a scale change reach the bar in no fixed order: the content's new scale, and WinUI's own resize to the size
/// Windows suggests, which is the size the window has at that moment times the change. Fitted before that suggestion was worked
/// out, the window ends up scaled twice. Both raise XamlRoot.Changed, so the bar asks again after each step, and any order ends at
/// the right size.</para>
/// </summary>
public static class PillFit
{
    /// <summary>What to change, or null when the window fits (or the scale hasn't settled yet).</summary>
    /// <param name="drawnAt">The scale the content is drawn at (XamlRoot.RasterizationScale).</param>
    /// <param name="laidOutFor">The scale the pill was laid out for.</param>
    /// <param name="screen">The scale of the screen the pill is on, 0 if unknown. A content scale that isn't the screen's is one
    /// left over from another screen: fitted to that, the pill had the wrong size for its taskbar, and the bar started again after
    /// every typing (review 12-25).</param>
    /// <param name="width">The pill's width at 100 %. Not a whole number where the pill has the size of a low taskbar's search
    /// box (see <see cref="PillSize"/>).</param>
    /// <param name="height">The pill's height at 100 %.</param>
    /// <param name="window">The window's place now. The fitted one has the same middle.</param>
    /// <param name="settling">Whether the scale or the main screen changed a moment ago: only then is a wrong size put right.</param>
    public static PillFitting? Find(double drawnAt, double laidOutFor, double screen, double width, double height, ScreenRect window, bool settling)
    {
        if (drawnAt <= 0 || (screen > 0 && !Same(drawnAt, screen)))
        {
            return null;
        }

        var rescaled = !Same(drawnAt, laidOutFor);
        var scale = rescaled ? drawnAt : laidOutFor;
        // a size divided by its scale and multiplied again can come out a hair under the whole number it was
        int w = (int)((width * scale) + Whole), h = (int)((height * scale) + Whole);
        if (!rescaled && (!settling || (window.Right - window.Left == w && window.Bottom - window.Top == h)))
        {
            return null;
        }

        return new PillFitting(scale, (window.Left + window.Right - w) / 2, (window.Top + window.Bottom - h) / 2, w, h, rescaled);
    }

    private const double Whole = 0.0001;

    private static bool Same(double a, double b) => Math.Abs(a - b) < 0.01;
}
