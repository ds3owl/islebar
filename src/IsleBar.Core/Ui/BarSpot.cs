namespace IsleBar.Core.Ui;

/// <summary>
/// Where the pill goes when it is taken out of the taskbar to type in, and what the windows above it stay clear of.
/// All values are screen pixels.
///
/// <para>An auto-hide taskbar slides off the bottom of the screen and takes its buttons along. Read then, the pill's place is
/// below the edge: the input box opened where nobody could see it, and the results, placed above the slid taskbar, covered the box
/// (review 12-25). So everything is worked out for the place the taskbar has while it is out — and holds whether Windows reports a
/// hidden taskbar's buttons where they slid to, or where they come back to.</para>
/// </summary>
public static class BarSpot
{
    /// <summary>A search box at least this much of the pill's width is the full one, which the pill covers. "Icon only" and "icon
    /// and label" are far narrower, and the pill centred on those covered the buttons beside them (review 10-03).</summary>
    public const double FullBoxShare = 0.6;

    /// <summary>
    /// Whether the taskbar's search box is the full one. Measured at the taskbar's own scale: right after the main screen changed
    /// from 200 % to 100 %, a full box is only half the width the pill still has (review 12-25).
    /// </summary>
    /// <param name="boxWidth">The search box's width in pixels.</param>
    /// <param name="pillWidth">The pill's width at 100 %.</param>
    /// <param name="taskbarDpi">The taskbar's DPI now.</param>
    public static bool IsFullBox(int boxWidth, double pillWidth, uint taskbarDpi)
        => boxWidth > 0 && boxWidth >= pillWidth * (taskbarDpi / 96.0) * FullBoxShare;

    /// <summary>
    /// Where a pill begins that has another size than the one its place was worked out for: around the same middle. A place on a
    /// low taskbar is for the size of the search box there, and the pill takes that size only while nobody types in it (see
    /// <see cref="PillSize"/>) — placed at the same corner instead, a box someone typed in stood beside its place.
    /// </summary>
    /// <param name="at">Where a pill of <paramref name="placeSize"/> begins.</param>
    /// <param name="placeSize">The width or height the place is for.</param>
    /// <param name="size">The width or height the pill has.</param>
    public static int Around(int at, int placeSize, int size) => at + ((placeSize - size) / 2);

    /// <summary>The taskbar's top edge while it is out. Only an auto-hide one that has slid down reaches below the screen.</summary>
    public static int TaskbarTop(int top, int bottom, ScreenRect screen) => top - SlidBy(bottom, screen);

    /// <summary>The bottom edge of a taskbar at the top of the screen while it is out. An auto-hide one slides up, past the top.</summary>
    public static int TaskbarBottom(int top, int bottom, ScreenRect screen) => bottom + SlidUpBy(top, screen);

    /// <summary>
    /// Where the pill goes on the screen: its place on the taskbar, moved back by as much as the taskbar has slid off, and always
    /// whole on <paramref name="screen"/>.
    /// </summary>
    /// <param name="taskbarTop">The taskbar's top edge when (x, y) was read.</param>
    /// <param name="taskbarBottom">The taskbar's bottom edge at the same moment.</param>
    /// <param name="taskbar">The edge of the screen the taskbar is at.</param>
    public static (int X, int Y) OnScreen(int x, int y, int width, int height, int taskbarTop, int taskbarBottom, ScreenRect screen,
        TaskbarEdge taskbar = TaskbarEdge.Bottom)
    {
        var middle = y + (height / 2);
        if (middle >= taskbarTop && middle < taskbarBottom)   // it slid off with the taskbar; otherwise it is where it comes back to
        {
            y += taskbar == TaskbarEdge.Top ? SlidUpBy(taskbarTop, screen) : -SlidBy(taskbarBottom, screen);
        }

        return (Within(x, width, screen.Left, screen.Right), Within(y, height, screen.Top, screen.Bottom));
    }

    /// <summary>
    /// The edge that windows opening above the pill stay above: the taskbar's top — or the pill's own, where the pill is above the
    /// taskbar (no room for it there) or had to be moved up to be on the screen.
    /// </summary>
    public static int PopupEdge(int taskbarTop, int pillTop) => Math.Min(taskbarTop, pillTop);

    /// <summary>The same for a pill in a taskbar at the top, whose windows open below it: they stay below both.</summary>
    public static int PopupEdgeBelow(int taskbarBottom, int pillBottom) => Math.Max(taskbarBottom, pillBottom);

    /// <summary>
    /// Whether the pill moves while someone types in it. It stays where it is unless the main screen changed under it: then it goes
    /// to its place on the taskbar — or, with no place there, only if it isn't whole on the main screen: left behind on another one or
    /// on none, or grown past the edge by a larger scale, with its icon cut off.
    /// </summary>
    /// <param name="hasPlace">Whether the pill has a place on the taskbar now.</param>
    /// <param name="screenChanged">Whether the main screen changed a moment ago (the taskbar takes a few seconds to settle).</param>
    /// <param name="pill">The pill's window.</param>
    /// <param name="screen">The main screen now.</param>
    public static bool MovesWhileTyping(bool hasPlace, bool screenChanged, ScreenRect pill, ScreenRect screen)
    {
        var onScreen = pill.Left >= screen.Left && pill.Right <= screen.Right && pill.Top >= screen.Top && pill.Bottom <= screen.Bottom;
        return screenChanged && (hasPlace || !onScreen);
    }

    private static int SlidBy(int taskbarBottom, ScreenRect screen) => Math.Max(0, taskbarBottom - screen.Bottom);

    private static int SlidUpBy(int taskbarTop, ScreenRect screen) => Math.Max(0, screen.Top - taskbarTop);

    private static int Within(int at, int size, int from, int to) => Math.Max(from, Math.Min(at, to - size));
}
