namespace IsleBar.Core.History;

/// <summary>
/// What the long-question box begins with. It takes a moment to open, and what is typed meanwhile still lands in the input box.
/// </summary>
public static class ComposeHandover
{
    /// <summary>
    /// The text handed over, with what was typed since behind it. If the input box was changed in another way (typed in the middle),
    /// the text handed over stays as it was.
    /// </summary>
    /// <param name="opening">The text the long-question box was opened with.</param>
    /// <param name="shown">What the input box held then. Nothing, if it was opened from an empty one.</param>
    /// <param name="now">What the input box holds now.</param>
    public static string TextFor(string opening, string shown, string now)
    {
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(now);
        return now.StartsWith(shown, StringComparison.Ordinal) ? opening + now[shown.Length..] : opening;
    }
}
