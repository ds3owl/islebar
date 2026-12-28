using IsleBar.Core.Launch;

namespace IsleBar.Core.Island;

/// <summary>
/// The end of an agent's turn that no hook reports and only the session's record tells of: stopped with Esc, or (Codex) failed. The
/// bar keeps it until the session's item shows it. A line of the record is read once, and an end whose moment was missed — a hook of
/// another agent wrote just then, or the state file was held — left the pill at "working" for hours (review 12-25).
/// </summary>
/// <param name="At">When the turn ended.</param>
/// <param name="Failure">The notice of a failed turn. Null = the person stopped it.</param>
public sealed record TurnEnd(DateTimeOffset At, ActivityState? Failure = null)
{
    /// <summary>Whether this ended the turn the state is about: a turn that began later has nothing to do with it.</summary>
    public bool Ends(ActivityState current)
    {
        ArgumentNullException.ThrowIfNull(current);
        return current.Kind is ActivityKind.AgentWorking or ActivityKind.AgentPermission && At.ToUnixTimeMilliseconds() / 1000.0 > current.TurnStart;
    }

    /// <summary>The session's state after it. Null = clear it. A subagent's question that is still open stays (Claude: one asked after it).</summary>
    public ActivityState? After(ActivityState current, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(current);
        return current.Agent == AgentKind.Claude ? AgentQuestion.Stopped(current, At, now)
            : Failure is { } notice ? CodexAsks.Failed(current, notice)
            : CodexAsks.Stopped(current);
    }
}
