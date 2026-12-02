using IsleBar.Core.Island;

namespace IsleBar.Core.SystemWatch;

/// <summary>
/// The last few notices the island showed, so one that went by in a few seconds can be read again (issue #5). In memory only:
/// gone on restart, and <see cref="Clear"/> empties it at once (before sharing the screen, say). Newest first.
/// A notice is told apart by its source and its start time (<see cref="ActivityState.T0"/>): the watchers keep the start time
/// when they only rewrite the text (battery percent, a calendar countdown), and change it for a new notice — so a rewrite
/// updates the entry, and a new copy or message adds one. Copied text arrives here already masked, as on the island.
/// Used from the UI thread only.
/// </summary>
public sealed class RecentNotices
{
    /// <summary>How many are kept.</summary>
    public const int Capacity = 5;

    /// <summary>One remembered notice.</summary>
    public sealed record Item(string Id, string Title, string? Msg, string? Glyph, DateTimeOffset At, bool Clipboard);

    private readonly List<Item> _items = [];
    private HashSet<string> _present = [];

    /// <summary>Newest first, at most <see cref="Capacity"/>.</summary>
    public IReadOnlyList<Item> Items => _items;

    /// <summary>Goes up whenever <see cref="Items"/> changes, so an open list knows to redraw.</summary>
    public int Version { get; private set; }

    /// <summary>
    /// Looks at what the island has this moment and remembers notices it hasn't seen yet. A notice still showing since the last
    /// look is not added again (also after <see cref="Clear"/>, or after it was pushed out by newer ones).
    /// Copied items are left out unless <paramref name="includeClipboard"/>.
    /// </summary>
    public void Observe(IEnumerable<ActivityState> items, bool includeClipboard)
    {
        ArgumentNullException.ThrowIfNull(items);
        var present = new HashSet<string>();
        foreach (var state in items)
        {
            if (state.Kind != ActivityKind.Notice || state.SourcePath is not { } source)
            {
                continue;
            }

            var title = string.IsNullOrWhiteSpace(state.Title) ? state.Name : state.Title;
            if (string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            var clipboard = IsClipboard(source);
            if (clipboard && !includeClipboard)
            {
                continue;
            }

            var id = source + "|" + (state.T0?.ToString("R", System.Globalization.CultureInfo.InvariantCulture) ?? "");
            present.Add(id);
            var at = _items.FindIndex(i => i.Id == id);
            if (at >= 0)
            {
                var old = _items[at];
                if (old.Title != title || old.Msg != state.Msg || old.Glyph != state.Glyph)
                {
                    _items[at] = old with { Title = title, Msg = state.Msg, Glyph = state.Glyph };   // the text was rewritten: keep its place
                    Version++;
                }

                continue;
            }

            if (_present.Contains(id))
            {
                continue;   // still showing, but cleared or pushed out — not new
            }

            _items.Insert(0, new Item(id, title, state.Msg, state.Glyph, state.UpdatedAt, clipboard));
            if (_items.Count > Capacity)
            {
                _items.RemoveRange(Capacity, _items.Count - Capacity);
            }

            Version++;
        }

        _present = present;
    }

    /// <summary>Forgets every remembered notice (the list's Clear button). The Windows clipboard is not touched.</summary>
    public void Clear()
    {
        if (_items.Count > 0)
        {
            _items.Clear();
            Version++;
        }
    }

    /// <summary>Forgets the copied items only — when "include copied items" or the copy notices are turned off.</summary>
    public void DropClipboard()
    {
        if (_items.RemoveAll(i => i.Clipboard) > 0)
        {
            Version++;
        }
    }

    private static bool IsClipboard(string source) => source == SystemNotice.SourcePrefix + "clipboard";
}
