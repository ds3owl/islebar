namespace IsleBar.Core.Ui;

/// <summary>
/// The size the pill takes on a taskbar that is lower than the usual one. All values are screen pixels.
///
/// <para>Windows 11 has a setting "Taskbar size: Small" (Settings ▸ Personalization ▸ Taskbar, seen on build 26300): the taskbar
/// is 32 high at 100 % instead of 48, and its search box 160×26 instead of 220×32. The pill kept its own size, centred on that
/// box, and reached 30 past it on both sides: over 24 of the Start button's 31 and 24 of the first app button's 30 (measured
/// 12-27). So on such a taskbar the pill takes the size of the box it covers, and its content is drawn that much smaller.</para>
///
/// <para>Every method gives null where the pill keeps its own size — the usual taskbar, where nothing changes.</para>
/// </summary>
public static class PillSize
{
    /// <summary>A place at least this much of the pill's height is as high as the pill. The small taskbar's box is 0.81 of it;
    /// a pixel lost to rounding at an odd scale is 0.97.</summary>
    public const double SameHeightShare = 0.92;

    /// <summary>Lower than this share of the pill's height, nothing is fitted: that is no place for a pill, and its content
    /// could not be read.</summary>
    public const double LeastShare = 0.5;

    /// <summary>A taskbar lower than this many times the pill's height is a low one. The usual taskbar is 1.5 times as high as
    /// the pill, the small one just as high.</summary>
    public const double LowBandShare = 1.4;

    /// <summary>What stays free above and below a pill that has no search box to cover, at 100 %: as much as Windows leaves
    /// around its own box on the small taskbar (26 in 32).</summary>
    public const double BandMargin = 3;

    /// <summary>The size over the real search box: the box's own where that is lower than the pill, never wider than the pill.</summary>
    /// <param name="boxWidth">The search box's width.</param>
    /// <param name="boxHeight">The search box's height.</param>
    /// <param name="bandHeight">The taskbar's height, 0 if it wasn't read. Only in a taskbar that is itself low is the pill
    /// fitted: one odd reading of the box, while the taskbar is laid out anew, must not change the pill's size on the usual one.</param>
    /// <param name="pillWidth">The pill's own width at the taskbar's scale.</param>
    /// <param name="pillHeight">The pill's own height at the taskbar's scale.</param>
    public static (int Width, int Height)? OverBox(int boxWidth, int boxHeight, int bandHeight, double pillWidth, double pillHeight)
        => boxWidth > 0 && pillWidth > 0 && bandHeight > 0 && bandHeight < pillHeight * LowBandShare && IsLower(boxHeight, pillHeight)
            ? ((int)Math.Min(boxWidth, pillWidth), boxHeight)
            : null;

    /// <summary>
    /// The size on a taskbar with no search box, where the pill stands at the left edge: lowered to leave
    /// <see cref="BandMargin"/> free above and below it, and narrowed by as much, where the taskbar is too low for its own height.
    /// </summary>
    /// <param name="bandHeight">The taskbar's height.</param>
    /// <param name="pillWidth">The pill's own width at the taskbar's scale.</param>
    /// <param name="pillHeight">The pill's own height at the taskbar's scale.</param>
    /// <param name="scale">The taskbar's scale (1.0 = 100 %).</param>
    public static (int Width, int Height)? InBand(int bandHeight, double pillWidth, double pillHeight, double scale)
    {
        var height = (int)(bandHeight - (2 * BandMargin * scale));
        return bandHeight > 0 && pillWidth > 0 && scale > 0 && IsLower(height, pillHeight)
            ? ((int)(pillWidth * height / pillHeight), height)
            : null;
    }

    /// <summary>
    /// How much smaller the content is drawn in a window of this height: laid out at the pill's own height and scaled as a whole,
    /// so that every part keeps its place. 1 where the window is as high as the pill, or higher.
    /// </summary>
    /// <param name="windowHeight">The window's height, in the units the content is laid out in.</param>
    /// <param name="pillHeight">The pill's own height in the same units.</param>
    public static double Drawn(double windowHeight, double pillHeight)
        => windowHeight > 0 && pillHeight > 0 && windowHeight < pillHeight ? windowHeight / pillHeight : 1;

    /// <summary>
    /// The size to write a hint text at so that it fits into the room it has: its own size where it fits, otherwise smaller in
    /// proportion, in half steps, and never below <paramref name="least"/> (what is still too long is cut off at its end as before).
    /// </summary>
    /// <param name="textWidth">The text's width at <paramref name="size"/>.</param>
    /// <param name="room">The width it has.</param>
    /// <param name="size">The size it is written at where it fits.</param>
    /// <param name="least">The smallest size that is still read with ease.</param>
    public static double HintSize(double textWidth, double room, double size, double least)
        => size > 0 && room > 0 && textWidth > room
            ? Math.Max(Math.Min(least, size), Math.Floor(size * room / textWidth * 2) / 2)
            : size;

    private static bool IsLower(int height, double pillHeight)
        => pillHeight > 0 && height < pillHeight * SameHeightShare && height >= pillHeight * LeastShare;
}
