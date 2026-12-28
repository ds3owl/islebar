namespace IsleBar.Core.History;

/// <summary>
/// Browses previous questions with ↑/↓ in Claude mode. Same behaviour as the Python version's <c>key_updown</c>.
///
/// Key point: <b>text being typed is never lost</b>. On the first ↑ the current input is stashed,
/// and it is handed back when ↓ returns all the way to the bottom.
///
/// The input box has one line and keeps only the first line of a text with line breaks. A question written in the long-question box
/// came back cut to that line: ↑ and Enter sent only the start, and the box no longer held what was put in, so every ↑ began at the
/// newest question again (review 12-25). So it is shown on one line here, and <see cref="Question"/> gives the whole one back.
/// </summary>
public sealed class HistoryNavigator(IReadOnlyList<string> history)
{
    private static readonly char[] LineBreaks = ['\r', '\n', '\v', '\f', '\u0085', '\u2028', '\u2029'];
    private static readonly char[] OtherBreaks = ['\v', '\f', '\u0085', '\u2028', '\u2029'];

    private readonly IReadOnlyList<string> _history = history ?? throw new ArgumentNullException(nameof(history));

    /// <summary>What ↑/↓ last put in the input box, and the text it stands for. Null = the box holds only what was typed.</summary>
    private string? _shown;
    private string? _whole;

    /// <summary>Current browsing position. null = still typing a new entry.</summary>
    public int? Position { get; private set; }

    /// <summary>The text being typed when ↑ was first pressed.</summary>
    public string Draft { get; private set; } = string.Empty;

    /// <summary>Whether we are currently browsing.</summary>
    public bool IsBrowsing => Position is not null;

    /// <summary>
    /// Typing or switching modes forgets the position — so the next ↑ starts from the bottom again.
    /// </summary>
    public void Reset()
    {
        Position = null;
        Draft = string.Empty;
    }

    /// <summary>
    /// The input box changed. Anything but the text ↑/↓ put there is typing; that text itself is not, or ↑ would never get past the
    /// newest question.
    /// </summary>
    public void BoxChanged(string? boxText)
    {
        if (boxText != _shown)
        {
            Reset();
            _shown = _whole = null;
        }
    }

    /// <summary>The question the input box stands for: one brought back with ↑/↓ and not edited since has its line breaks again.</summary>
    public string Question(string? boxText)
        => _whole is not null && boxText == _shown ? _whole : boxText ?? string.Empty;

    /// <summary>
    /// Text that was taken out of the input box unsent goes back into it (<see cref="TextKeeper"/>). Returns the text for the input
    /// box; <see cref="Question"/> gives the whole one back, as for a question brought back with ↑.
    /// </summary>
    public string PutBack(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Reset();
        _whole = text;
        _shown = OneLine(text);
        return _shown;
    }

    /// <summary><paramref name="text"/> as the one-line input box can hold it: each line break (with the spaces around it) is one space.</summary>
    public static string OneLine(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.IndexOfAny(LineBreaks) < 0
            ? text
            : string.Join(' ', text.Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    /// <summary>
    /// Pasted text with the line breaks other programs use as plain ones: Word copies a manual line break as a vertical tab,
    /// and the one-line input box kept only the text before it (review 12-26). "\r\n" stays as it is.
    /// </summary>
    public static string PlainBreaks(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.IndexOfAny(OtherBreaks) < 0
            ? text
            : string.Create(text.Length, text, static (to, from) =>
            {
                for (var i = 0; i < from.Length; i++)
                {
                    to[i] = Array.IndexOf(OtherBreaks, from[i]) < 0 ? from[i] : '\n';
                }
            });
    }

    /// <summary>One step up (older question). Returns the text for the input box. Null if there is no history.</summary>
    public string? Up(string? currentText) => Move(-1, currentText);

    /// <summary>One step down (newer question → the text being typed). Returns the text for the input box. Null if there is no history.</summary>
    public string? Down(string? currentText) => Move(+1, currentText);

    /// <summary>
    /// Moves by <paramref name="delta"/> (-1 = up/older, +1 = down/newer).
    /// Returns the text for the input box. Null if the history is empty (does nothing).
    /// </summary>
    public string? Move(int delta, string? currentText)
    {
        if (_history.Count == 0)
        {
            return null;
        }

        if (Position is null)
        {
            // start at the bottom (= one past the history) and stash the text being typed
            Position = _history.Count;
            Draft = Question(currentText);
        }

        Position = Math.Clamp(Position.Value + delta, 0, _history.Count);
        _whole = Position.Value < _history.Count ? _history[Position.Value] : Draft;
        _shown = OneLine(_whole);
        return _shown;
    }
}
