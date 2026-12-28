namespace IsleBar.Core.Search;

/// <summary>
/// Which result Enter opens in file search. Results come a moment after the text they are for, so the list on screen can be behind
/// the text in the box, or be filled again under the person's eyes:
/// <list type="number">
/// <item>The list is for the text in the box: Enter opens its selected row (<see cref="Answers"/>).</item>
/// <item>It isn't yet: Enter waits, and opens the first result of the text it was pressed on. Typing on takes it back
/// (<see cref="StillWanted"/>, <see cref="OpensFirst"/>).</item>
/// <item>The list for the same text comes in again (the app list was read meanwhile): the highlighted item stays selected, wherever
/// it is now (<see cref="Selected"/>).</item>
/// </list>
/// </summary>
public static class ResultChoice
{
    /// <summary>Whether the list, filled for <paramref name="listFor"/>, is for the text in the box.</summary>
    public static bool Answers(string? listFor, string typed) => listFor == typed;

    /// <summary>Whether an Enter that is waiting for results still counts, with this text in the box now.</summary>
    public static bool StillWanted(string enterFor, string typed) => enterFor == typed;

    /// <summary>Whether results that just came in for <paramref name="resultsFor"/> are the ones a waiting Enter opens the first of.</summary>
    public static bool OpensFirst(string enterFor, string resultsFor, string typed) => enterFor == resultsFor && StillWanted(enterFor, typed);

    /// <summary>
    /// The row to select in a list that was just filled. For the same text the highlight stays on its item, also on the first row: an
    /// app that came in above it a moment later took its place, and an Enter just then opened the app instead of the file that was
    /// highlighted. Another text, or an item that is gone: the first.
    /// </summary>
    /// <param name="before">What tells the old list's items apart (a path, an app's id), in order.</param>
    /// <param name="selected">The row selected in the old list.</param>
    /// <param name="now">The new list's items, likewise.</param>
    /// <param name="sameText">Whether both lists are for the same text.</param>
    public static int Selected(IReadOnlyList<string> before, int selected, IReadOnlyList<string> now, bool sameText)
    {
        if (!sameText || selected < 0 || selected >= before.Count)
        {
            return 0;
        }

        for (var i = 0; i < now.Count; i++)
        {
            if (string.Equals(now[i], before[selected], StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return 0;
    }
}
