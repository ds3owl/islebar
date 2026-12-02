namespace IsleBar.Core.Island;

/// <summary>
/// The one thing to show on the island now, plus a "there is more" marker.
/// </summary>
/// <param name="Primary">State to show. Null when nothing is going on.</param>
/// <param name="ExtraCount">How many are hidden behind it. 0 means no dot is drawn.</param>
public sealed record IslandSnapshot(ActivityState? Primary, int ExtraCount)
{
    /// <summary>Nothing going on (the usual search bar).</summary>
    public static readonly IslandSnapshot Empty = new(null, 0);

    /// <summary>Whether there is anything to show.</summary>
    public bool IsActive => Primary is not null;

    /// <summary>Whether the small dot should be drawn.</summary>
    public bool HasMore => ExtraCount > 0;
}

/// <summary>
/// Picks one when several things happen at once.
/// Priority follows the value order of <see cref="ActivityKind"/> (a finished timer sits just below music); ties go to <b>the most recently changed</b>.
/// (decision 09-29: instead of opening several windows, show the single most urgent one + a small dot at the end.)
/// </summary>
public static class IslandSelector
{
    public static IslandSnapshot Select(IReadOnlyList<ActivityState> activities)
        => Select(activities, DateTimeOffset.UtcNow);

    /// <summary>
    /// As <see cref="Select(IReadOnlyList{ActivityState})"/>, with a finished plain timer ranked just below music (issue #6): a timer
    /// that may now wait until you click must not take the song off the pill — the song stays and the green border says the timer
    /// ended. It still comes before a finished agent task and "working".
    /// </summary>
    public static IslandSnapshot Select(IReadOnlyList<ActivityState> activities, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(activities);
        if (activities.Count == 0)
        {
            return IslandSnapshot.Empty;
        }

        var best = activities[0];
        var bestRank = Rank(best, now);
        for (var i = 1; i < activities.Count; i++)
        {
            var rank = Rank(activities[i], now);
            if (rank < bestRank || (rank == bestRank && activities[i].UpdatedAt > best.UpdatedAt))   // smaller = more urgent; a tie goes to the most recent
            {
                (best, bestRank) = (activities[i], rank);
            }
        }

        return new IslandSnapshot(best, activities.Count - 1);
    }

    /// <summary>Urgency (smaller = more urgent): the <see cref="ActivityKind"/> value ×2, a finished plain timer between music and agent done.</summary>
    private static int Rank(ActivityState state, DateTimeOffset now)
        => TimerParser.IsFinishedPlain(state, now) ? ((int)ActivityKind.Music * 2) + 1 : (int)state.Kind * 2;
}
