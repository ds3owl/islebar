namespace IsleBar.Core.Ui;

/// <summary>
/// Which colour the band around the pill takes from the taskbar beside it. Windows tints the taskbar by what lies behind it, so the
/// colour drifts by a step or two all day: the band was repainted 1,288 times in five days, mostly for differences nobody can see
/// (12-23). A new colour counts once two reads in a row agree — a single odd one (a full-screen video leaving) is ignored.
/// </summary>
public sealed class BesideColor
{
    /// <summary>Differences up to this much per channel (of 255) are the same colour.</summary>
    public const int Tolerance = 2;

    private (byte R, byte G, byte B)? _pending;

    /// <summary>Takes one read. Returns the colour to paint, or null to leave it as it is.</summary>
    /// <param name="read">The colour read, or null if the read is of no use.</param>
    /// <param name="painted">The colour the band has now.</param>
    public (byte R, byte G, byte B)? Take((byte R, byte G, byte B)? read, (byte R, byte G, byte B)? painted)
    {
        if (read is not { } color || (painted is { } now && Same(now, color)))
        {
            _pending = null;
            return null;
        }

        if (_pending is { } before && Same(before, color))
        {
            _pending = null;
            return color;
        }

        _pending = color;
        return null;
    }

    private static bool Same((byte R, byte G, byte B) a, (byte R, byte G, byte B) b)
        => Math.Abs(a.R - b.R) <= Tolerance && Math.Abs(a.G - b.G) <= Tolerance && Math.Abs(a.B - b.B) <= Tolerance;
}
