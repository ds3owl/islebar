namespace IsleBar.Core.Ui;

/// <summary>
/// Where the windows that open at the pill go when the taskbar is at the top of the screen: below the pill, down to the bottom of the
/// work area — the mirror image of a taskbar at the bottom, where they open above it. Opened above it here too, they lay over the
/// input box or off the screen. All values are screen pixels.
/// </summary>
public static class PopupSpot
{
    /// <summary>
    /// Whether windows open below <paramref name="edge"/> instead of above it: the taskbar is at the top, and the edge is up there with
    /// it. A pill with no place on such a taskbar opens at the bottom of the screen, and its windows above it as always.
    /// </summary>
    /// <param name="edge">The edge they stay clear of: the taskbar's, or the pill's own.</param>
    public static bool OpensBelow(TaskbarEdge taskbar, int edge, ScreenRect screen)
        => taskbar == TaskbarEdge.Top && edge - screen.Top < (screen.Bottom - screen.Top) / 2;

    /// <summary>The top left corner of a window that opens below <paramref name="edge"/>, centred on <paramref name="anchorX"/> and whole on the screen.</summary>
    /// <param name="gap">The space between the edge and the window.</param>
    /// <param name="side">The space kept to the left and right edge of the screen.</param>
    public static (int X, int Y) Below(int width, int height, int anchorX, int edge, ScreenRect screen, ScreenRect work, int gap, int side)
        => (Math.Max(screen.Left + side, Math.Min(anchorX - (width / 2), screen.Right - width - side)),
            Math.Max(screen.Top, Math.Min(edge + gap, work.Bottom - height)));

    /// <summary>How tall a window that opens below <paramref name="edge"/> may be: down to the bottom of the work area, less a margin.</summary>
    public static int RoomBelow(int edge, ScreenRect work, int margin) => Math.Max(0, work.Bottom - edge - margin);

    /// <summary>
    /// How many rows of a list are seen whole in <paramref name="room"/>. The arrow keys reached a row that was cut off on a low screen,
    /// and Enter opened it unseen. At least the first one.
    /// </summary>
    public static int WholeRows(IReadOnlyList<double> heights, double room)
    {
        var rows = 0;
        for (var used = 0.0; rows < heights.Count; rows++)
        {
            used += heights[rows];
            if (used > room + 0.5)   // layout rounds to whole pixels
            {
                break;
            }
        }

        return Math.Max(rows, Math.Min(1, heights.Count));
    }
}
