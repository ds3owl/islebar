using System.Globalization;
using IsleBar.Core.Launch;
using IsleBar.Core.Localization;

namespace IsleBar.Core.Island;

/// <summary>
/// The pill's messages about an agent's plan and failures (user 10-03): the usage limit was hit (red, until it resets), the turn
/// stopped on another error (red, half an hour or until the next prompt), and an early warning when a usage window passes 90%.
/// Built the same way for Claude Code (its hooks and status line) and Codex (its session record), so both read alike.
/// </summary>
public static class AgentNotices
{
    /// <summary>The early warning shows once per usage window, at this share used.</summary>
    public const double WarnAtPercent = 90;

    /// <summary>How long a "stopped by an error" notice stays if nothing else replaces it.</summary>
    public static readonly TimeSpan StoppedFor = TimeSpan.FromMinutes(30);

    private const string Clock = "";      // Segoe Fluent Icons: clock ("wait until")
    private const string Warning = "";    // Segoe Fluent Icons: warning

    public static string Name(string agent) => AgentKind.Label(agent);

    /// <summary>The plan's usage limit stopped the turn. Stays until <paramref name="resetsAt"/> (an hour if unknown).</summary>
    public static ActivityState UsageLimit(string agent, DateTimeOffset? resetsAt, LanguageStrings? text, DateTimeOffset now)
    {
        text ??= LanguageCatalog.For(LanguageCatalog.Fallback);
        return new ActivityState
        {
            RawKind = ActivityState.KindNotice,
            Agent = agent,
            Glyph = Clock,
            Title = text.UsageLimit.Replace("{a}", Name(agent), StringComparison.Ordinal),
            Msg = resetsAt is { } r ? text.ResetsAt.Replace("{}", Time(r), StringComparison.Ordinal) : null,
            State = "error",
            T0 = Seconds(now),
            Due = Seconds(resetsAt ?? now.AddHours(1)),
        };
    }

    /// <summary>The turn ended on an error other than the usage limit. <paramref name="reason"/>: login, billing, busy or anything else.</summary>
    public static ActivityState Stopped(string agent, StopReason reason, LanguageStrings? text, DateTimeOffset now)
    {
        text ??= LanguageCatalog.For(LanguageCatalog.Fallback);
        return new ActivityState
        {
            RawKind = ActivityState.KindNotice,
            Agent = agent,
            Glyph = Warning,
            Title = text.AgentStopped.Replace("{a}", Name(agent), StringComparison.Ordinal),
            Msg = reason switch
            {
                StopReason.Login => text.StopLogin,
                StopReason.Billing => text.StopBilling,
                StopReason.Busy => text.StopBusy,
                _ => text.StopError,
            },
            State = "error",
            T0 = Seconds(now),
            Due = Seconds(now + StoppedFor),
        };
    }

    /// <summary>A usage window passed <see cref="WarnAtPercent"/>: a plain notice (no border), shown briefly.</summary>
    public static ActivityState UsageHigh(string agent, double percent, DateTimeOffset? resetsAt, LanguageStrings? text, DateTimeOffset now)
    {
        text ??= LanguageCatalog.For(LanguageCatalog.Fallback);
        return new ActivityState
        {
            RawKind = ActivityState.KindNotice,
            Agent = agent,
            Glyph = Clock,
            Title = text.UsageHigh.Replace("{a}", Name(agent), StringComparison.Ordinal)
                                   .Replace("{p}", Math.Floor(percent).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal),
            Msg = resetsAt is { } r ? text.ResetsAt.Replace("{}", Time(r), StringComparison.Ordinal) : null,
            State = "run",
            T0 = Seconds(now),
        };
    }

    /// <summary>
    /// A failure that waited behind a question, now that the question is answered. Its time starts here: counted from the failure it could
    /// be over before the notice was ever seen, and the pill went from "needs an answer" to empty. A usage limit whose reset is known
    /// still ends then.
    /// </summary>
    public static ActivityState ShownAfter(ActivityState failed, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(failed);
        var shown = failed.Copy();
        if (shown is { T0: { } from, Due: { } due } && (shown.Glyph == Warning || shown.Msg is null))   // no text = the reset isn't known
        {
            (shown.T0, shown.Due) = (Seconds(now), Seconds(now) + (due - from));
        }

        return shown;
    }

    /// <summary>Whether this is a failure notice whose time isn't over: what a subagent's question then covers, to be shown again after it.</summary>
    public static bool IsStanding(ActivityState? state, DateTimeOffset now)
        => state is { Kind: ActivityKind.Notice, RunState: ActivityRunState.Error, Due: { } due } && due > Seconds(now);

    /// <summary>Claude Code's StopFailure error types (hooks reference) → why it stopped. Null for the usage limit (its own notice).</summary>
    public static StopReason? ClaudeReason(string? errorType) => errorType switch
    {
        "rate_limit" => null,
        "authentication_failed" or "oauth_org_not_allowed" or "cloud_credential_error" => StopReason.Login,
        "billing_error" or "account_on_hold" => StopReason.Billing,
        "overloaded" or "server_error" => StopReason.Busy,
        _ => StopReason.Other,
    };

    /// <summary>Local clock time, "HH:mm" — with the date in front when it isn't today ("10-04 05:42").</summary>
    public static string Time(DateTimeOffset at)
    {
        var local = at.ToLocalTime();
        return local.Date == DateTimeOffset.Now.Date
            ? local.ToString("HH:mm", CultureInfo.InvariantCulture)
            : local.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    private static double Seconds(DateTimeOffset at) => at.ToUnixTimeMilliseconds() / 1000.0;
}

public enum StopReason
{
    Login,
    Billing,
    Busy,
    Other,
}
