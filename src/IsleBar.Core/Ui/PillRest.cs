namespace IsleBar.Core.Ui;

/// <summary>A screen rectangle in pixels.</summary>
public readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom);

/// <summary>
/// When the pill may stop moving because nobody can see it: the display is off, or a full-screen game, video or the lock
/// screen covers the taskbar. Its bars and its breathing icon kept Windows' compositor drawing all that time (12-23).
/// It rests only after a moment out of sight and wakes at once.
/// </summary>
public sealed class PillRest
{
    public static readonly TimeSpan After = TimeSpan.FromSeconds(2);

    private DateTimeOffset? _hiddenSince;

    public bool Resting { get; private set; }

    /// <summary>Takes in whether the pill can be seen now. True if <see cref="Resting"/> changed.</summary>
    public bool Update(bool inSight, DateTimeOffset now)
    {
        if (inSight)
        {
            _hiddenSince = null;
        }
        else
        {
            _hiddenSince ??= now;
        }

        var rest = _hiddenSince is { } since && (now - since >= After || now < since);   // the clock set back: don't wait for it to catch up
        if (rest == Resting)
        {
            return false;
        }

        Resting = rest;
        return true;
    }

    /// <summary>Whether a window at the pill's spot is a full-screen one: it covers its whole monitor, and isn't a see-through overlay.</summary>
    public static bool Covers(ScreenRect window, ScreenRect monitor, bool seeThrough)
        => !seeThrough && monitor.Right > monitor.Left && monitor.Bottom > monitor.Top
           && window.Left <= monitor.Left && window.Top <= monitor.Top && window.Right >= monitor.Right && window.Bottom >= monitor.Bottom;
}
