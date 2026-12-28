using IsleBar.Core.Localization;

namespace IsleBar.Core.History;

/// <summary>Text that was taken out of the input box before it was sent.</summary>
/// <param name="Text">As written: a question brought back with ↑ and not edited has its line breaks (<see cref="HistoryNavigator.Question"/>).</param>
/// <param name="Mode">The mode it was written in. In another one, Enter would search the web for a question or ask an agent a search.</param>
/// <param name="At">When it was taken out.</param>
public sealed record KeptText(string Text, BarMode Mode, DateTimeOffset At);

/// <summary>
/// Keeps what was being written when the arrow menu closed by a click elsewhere, or when the settings or the "Replace the running
/// timer?" question took the input box, and decides whether it goes back in when typing starts again. It is there for "I clicked
/// away to close the menu and came back". Text that turns up much later, in another mode or in front of something else is a
/// surprise, and Enter would send it.
/// </summary>
/// <param name="kept">Text the bar before this one kept (<see cref="UnsentText"/>).</param>
public sealed class TextKeeper(KeptText? kept = null)
{
    /// <summary>How long unsent text counts.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    // One reference, replaced as a whole: the watchdog's thread reads it when it restarts the bar.
    private volatile KeptText? _kept = kept;

    /// <summary>
    /// Whether text from <paramref name="at"/> still counts. A time ahead of now is judged the same way: Windows sets the clock back
    /// a little now and then, but text from far ahead has no age that could be trusted.
    /// </summary>
    public static bool IsRecent(DateTimeOffset at, DateTimeOffset now) => (now - at).Duration() <= Limit;

    /// <summary>The text kept now, for the file that carries it over a restart. Null if there is none or it is too old.</summary>
    public KeptText? Current(DateTimeOffset now) => _kept is { } kept && IsRecent(kept.At, now) ? kept : null;

    /// <summary>
    /// Keeps the text of the input box (nothing to keep if it is blank). Text of the same mode that is still kept stays in front of
    /// it: two halves are better than one lost. Text of another mode is replaced — the two can't stand in one box.
    /// </summary>
    public void Keep(string? text, BarMode mode, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        _kept = Current(now) is { } before && before.Mode == mode
            ? new KeptText(before.Text.TrimEnd() + " " + text.TrimStart(), mode, now)
            : new KeptText(text, mode, now);
    }

    /// <summary>
    /// Typing starts: the text to put back into the input box, in its mode, or null. It is handed out once; text that is too old is
    /// dropped, and text that doesn't fit now stays kept for the next time.
    /// </summary>
    /// <param name="current">The mode the bar is in. Any other than the text's own or the default one was chosen by the person.</param>
    /// <param name="usable">The modes that are on, the default one first.</param>
    /// <param name="boxText">What is in the input box already (a dropped file): nothing is put in front of it.</param>
    /// <param name="timerAsked">"Replace the running timer?" is about to be asked in the empty box.</param>
    public KeptText? TakeBack(BarMode current, IReadOnlyList<BarMode> usable, string? boxText, bool timerAsked, DateTimeOffset now)
    {
        if (Current(now) is not { } kept)
        {
            _kept = null;
            return null;
        }

        var fits = usable.Contains(kept.Mode) && (current == kept.Mode || current == usable[0]);
        if (!fits || timerAsked || !string.IsNullOrEmpty(boxText))
        {
            return null;
        }

        _kept = null;
        return kept;
    }
}
