using System.Text.Json;
using System.Text.Json.Nodes;
using IsleBar.Core.Launch;

namespace IsleBar.Core.Island;

/// <summary>An instruction to write or clear an island state. If <see cref="Write"/> is null, clear it.</summary>
/// <param name="OnlyOver">If set, apply only while the session's current state is of this kind (otherwise leave it alone).</param>
/// <param name="FallbackName">Name to use when <see cref="Write"/> has none and the session's current state has none either.</param>
/// <param name="MayNotAnswer">The event doesn't prove that a pending question was answered (a subagent may still be waiting):
/// over a permission state, apply only if <see cref="AgentQuestion.StillOpen"/> says no.</param>
/// <param name="Finished">The tool call that finished, when that is the event.</param>
/// <param name="Codex">Which of a Codex session's agents the event is about; <see cref="CodexAsks.After"/> then decides what is written.</param>
/// <param name="FormAnswered">An MCP server got its answer: apply only if that is what the session's state asks for.</param>
public sealed record HookAction(string Id, ActivityState? Write, ActivityKind? OnlyOver = null, string? FallbackName = null,
    bool MayNotAnswer = false, HookCall? Finished = null, CodexEvent? Codex = null, bool FormAnswered = false);

/// <summary>
/// Turns notifications sent by agents into island items. Used by <c>islebar hook</c>.
/// <list type="bullet">
/// <item>Claude Code hooks (JSON on stdin): <c>Notification</c> = permission prompt / waiting for input → 🔔,
/// <c>Stop</c> = answer finished → ✅, <c>SessionEnd</c> = clear.</item>
/// <item>Codex <c>notify</c> (JSON as the last argument): <c>agent-turn-complete</c> → ✅.</item>
/// </list>
/// One item per session — done overwrites the permission prompt so both never linger together.
/// Anything unknown gives null (do nothing). <b>A hook must never block the agent</b>, so no exceptions are thrown.
/// </summary>
public static class AgentHook
{
    /// <param name="projectDir">
    /// <c>CLAUDE_PROJECT_DIR</c> that Claude Code passes to hooks (the folder the session started in). Used if present —
    /// <c>cwd</c> changes when the folder is switched within the session, which showed odd things like "Claude done · memory" (user feedback 09-30).
    /// </param>
    /// <param name="titleOf">
    /// Transcript path → session name (terminal tab name). Used instead of the folder name if present (user feedback 09-30: show the session name instead).
    /// Done notices show no folder either when there is no name (user feedback: no need to show the folder name on completion).
    /// </param>
    /// <param name="text">Strings for the usage-limit notice (the bar's language); English if not given.</param>
    /// <param name="limitReset">When the plan's limit lifts, from the last status line reading — StopFailure itself doesn't say.</param>
    public static HookAction? FromClaude(string? json, string? projectDir = null, Func<string?, string?>? titleOf = null,
        Localization.LanguageStrings? text = null, Func<DateTimeOffset?>? limitReset = null)
    {
        if (Parse(json) is not { } root)
        {
            return null;
        }

        var id = IdFor(AgentKind.Claude, Text(root, "session_id"));
        var folder = FolderName(string.IsNullOrWhiteSpace(projectDir) ? Text(root, "cwd") : projectDir);
        var eventName = Text(root, "hook_event_name");
        // The session title comes from the transcript (a read of its tail) — skip it for PostToolUse, which fires on every tool
        // call and only matters over a pending permission state (the CLI then keeps that state's name). (code review 10-01)
        var title = eventName is "PostToolUse" or "PostToolUseFailure" ? null : titleOf?.Invoke(Text(root, "transcript_path"));
        return eventName switch
        {
            // An MCP server's question was answered. The tool that asked it goes on, and the orange used to stay until it was through
            // (review 12-25).
            "Notification" when Text(root, "notification_type") is "elicitation_response" or "elicitation_complete" => new HookAction(id, new ActivityState
            {
                RawKind = ActivityState.KindAgentWorking,
                Agent = AgentKind.Claude,
                State = "run",
                Transcript = Text(root, "transcript_path"),
            }, OnlyOver: ActivityKind.AgentPermission, FormAnswered: true),
            // ignore "waiting for input" (after a period without input) — the done mark (✓) is already up, and the long English sentence
            // was truncated like "Claude Claude is waitin…" (user feedback 09-29). Only permission prompts are raised.
            "Notification" when IsIdle(root) || !NeedsAnswer(root) => null,
            "Notification" => new HookAction(id, new ActivityState
            {
                RawKind = ActivityState.KindAgentPermission,
                Agent = AgentKind.Claude,
                Name = title ?? folder,   // the window needing an answer must be identifiable, so fall back to the folder if there is no name
                State = "run",
                Transcript = Text(root, "transcript_path"),   // the bar watches it for an Esc (no hook fires then — review 10-03)
                McpForm = Text(root, "notification_type") is "elicitation_dialog" or "elicitation_url_dialog" ? true : null,
            }),
            "UserPromptSubmit" => new HookAction(id, new ActivityState
            {
                RawKind = ActivityState.KindAgentWorking,
                Agent = AgentKind.Claude,
                Name = title,
                State = "run",
                T0 = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0,
                Transcript = Text(root, "transcript_path"),
            }, MayNotAnswer: IsAgentReport(Text(root, "prompt"))),
            // A permission prompt / question was answered: the tool then runs and PostToolUse (or PostToolUseFailure) arrives —
            // turn the orange "needs an answer" back into "working" so the border doesn't linger until the whole turn ends
            // (user 10-01). Only over a permission state, so the many ordinary tool calls change nothing — and only if the question
            // was the one answered: subagents' tool calls come here too, while another agent still waits (12-23).
            // A failure with is_interrupt is no different: it says that one call was aborted, not that the turn was stopped, and it
            // cleared the pill while Claude worked on. Esc is read from the record (review 12-25).
            "PostToolUse" or "PostToolUseFailure" => new HookAction(id, new ActivityState
            {
                RawKind = ActivityState.KindAgentWorking,
                Agent = AgentKind.Claude,
                Name = title,
                State = "run",
                T0 = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0,
                Transcript = Text(root, "transcript_path"),
            }, OnlyOver: ActivityKind.AgentPermission, MayNotAnswer: true, Finished: new HookCall(Text(root, "tool_use_id"), Took(root))),
            // the main conversation's turn can end while a subagent in the background waits for an answer
            "Stop" => new HookAction(id, Done(AgentKind.Claude, title), MayNotAnswer: true),
            // the turn failed: the usage limit (red until it resets) or another error (login, billing, busy servers…) — user 10-03
            // Claude Code calls the field "error" (hooks reference); reading "error_type" showed every failure as "stopped by an
            // error", the usage limit too (review 12-22). A subagent in the background may still wait for an answer then.
            "StopFailure" => new HookAction(id, AgentNotices.ClaudeReason(Text(root, "error") ?? Text(root, "error_type")) is { } reason
                ? AgentNotices.Stopped(AgentKind.Claude, reason, text, DateTimeOffset.UtcNow)
                : AgentNotices.UsageLimit(AgentKind.Claude, ResetTime(root) ?? limitReset?.Invoke(), text, DateTimeOffset.UtcNow), MayNotAnswer: true),
            "SessionEnd" => new HookAction(id, null),
            _ => null,
        };
    }

    /// <summary>A prompt nobody typed: Claude Code hands a finished background agent's report to the conversation as one.</summary>
    private static bool IsAgentReport(string? prompt)
        => prompt?.TrimStart().StartsWith("<task-notification>", StringComparison.Ordinal) == true;

    /// <summary>How long the tool itself ran (<c>duration_ms</c>, without the wait for an answer). Null if not given.</summary>
    private static TimeSpan? Took(JsonObject root)
        => root["duration_ms"] is JsonValue v && v.TryGetValue(out double ms) && ms is >= 0 and < 1e10 ? TimeSpan.FromMilliseconds(ms) : null;

    /// <summary>When Claude Code's usage limit lifts, if the event says so (<c>rate_limit.reset_time</c>, Unix seconds). Null if not given.</summary>
    private static DateTimeOffset? ResetTime(JsonObject root)
        => (root["rate_limit"] as JsonObject)?["reset_time"] is JsonValue v && v.TryGetValue(out long epoch)
            ? AgentUsage.FromUnixTime(epoch)
            : null;

    /// <summary>
    /// Codex lifecycle hooks (Codex 0.15x+, JSON on stdin, same shape as Claude's): <c>UserPromptSubmit</c> = working,
    /// <c>PermissionRequest</c> = needs an answer (orange), <c>PostToolUse</c> = answered → working again, <c>Stop</c> = done,
    /// <c>SessionEnd</c> = clear. The legacy <c>notify</c> only ever said "done", so Codex had no working/orange light (user 10-01).
    /// Subagents' events come here too, under the main conversation's id: see <see cref="CodexAsks"/>.
    /// </summary>
    public static HookAction? FromCodexHook(string? json)
    {
        if (Parse(json) is not { } root)
        {
            return null;
        }

        var id = IdFor(AgentKind.Codex, Text(root, "session_id"));
        var folder = FolderName(Text(root, "cwd"));
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        var eventName = Text(root, "hook_event_name");
        var record = Text(root, "transcript_path");
        var who = new CodexEvent(eventName ?? string.Empty, SubagentOf(root, record), CodexAsks.CallOf(Text(root, "tool_name"), root["tool_input"]), record);
        // Codex has no session title like Claude's, so the prompt is the name ("Codex working · Fix the login bug…"); the later
        // events carry no prompt and keep that name (the CLI copies it over), falling back to the folder (user 10-01: same feel as Claude)
        return eventName switch
        {
            // the instructions a subagent is given: nobody typed them, and the session works already
            "UserPromptSubmit" when who.Agent is not null => null,
            "UserPromptSubmit" => new HookAction(id, new ActivityState
            {
                RawKind = ActivityState.KindAgentWorking, Agent = AgentKind.Codex, Name = PromptName(Text(root, "prompt")) ?? folder, State = "run", T0 = now,
                Transcript = record,
            }, Codex: who),
            "PermissionRequest" => new HookAction(id, new ActivityState
            {
                RawKind = ActivityState.KindAgentPermission, Agent = AgentKind.Codex, State = "run",
            }, FallbackName: folder, Codex: who),
            "PostToolUse" => new HookAction(id, new ActivityState
            {
                RawKind = ActivityState.KindAgentWorking, Agent = AgentKind.Codex, State = "run", T0 = now,
            }, OnlyOver: ActivityKind.AgentPermission, FallbackName: folder, Codex: who),
            "Stop" when who.Agent is not null => null,
            "Stop" => new HookAction(id, Done(AgentKind.Codex, null), FallbackName: folder, Codex: who),
            "SessionEnd" => new HookAction(id, null),
            _ => null,
        };
    }

    /// <summary>
    /// The subagent a Codex event is about, or null for the main conversation. Codex names it (<c>agent_id</c>) for the agents a
    /// conversation starts; its other helpers (a review) can be told by their record, whose name has another id than the session.
    /// </summary>
    private static string? SubagentOf(JsonObject root, string? record)
        => Text(root, "agent_id") is { Length: > 0 } agent ? agent
            : CodexDesktop.ThreadId(record) is { } thread && Guid.TryParseExact(Text(root, "session_id"), "D", out var session) && thread != session
                ? thread.ToString("D")
                : null;

    /// <summary>
    /// Antigravity CLI hooks (<c>~/.gemini/config/hooks.json</c>, JSON on stdin with camelCase keys — payloads recorded on PC 12-02,
    /// agy 1.5.21): <c>PreInvocation</c> with <c>invocationNum</c> 0 = a prompt was sent → working; <c>Stop</c> = the turn ended →
    /// done, or cleared when the person cancelled it, or red when it failed. Antigravity has no event for "waiting for your
    /// approval" and none for the session ending, so there is no orange light and no clearing on exit (the pill clears when its
    /// terminal closes, through the recorded process).
    /// </summary>
    public static HookAction? FromAntigravityHook(string? json, Localization.LanguageStrings? text = null)
    {
        if (Parse(json) is not { } root)
        {
            return null;
        }

        var id = IdFor(AgentKind.Antigravity, Text(root, "conversationId"));
        var folder = FolderName(Text(root, "cwd"));
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        switch (Text(root, "hookEventName"))
        {
            // fires before every model call; only the first of a prompt starts "working" (later ones would restart its clock)
            case "PreInvocation" when root["invocationNum"] is JsonValue n && n.TryGetValue<int>(out var number) && number == 0:
                return new HookAction(id, new ActivityState
                {
                    RawKind = ActivityState.KindAgentWorking,
                    Agent = AgentKind.Antigravity,
                    Name = PromptName(Text(root, "lastUserInput")) ?? folder,
                    State = "run",
                    T0 = now,
                });
            case "Stop":
                var reason = Text(root, "terminationReason");
                if (reason == "USER_CANCELED")
                {
                    return new HookAction(id, null, OnlyOver: ActivityKind.AgentWorking);
                }

                if (reason == "ERROR")
                {
                    var error = Text(root, "error") ?? string.Empty;
                    return new HookAction(id, IsQuota(error)
                        ? AgentNotices.UsageLimit(AgentKind.Antigravity, null, text, DateTimeOffset.UtcNow)
                        : AgentNotices.Stopped(AgentKind.Antigravity, StopReason.Other, text, DateTimeOffset.UtcNow));
                }

                // the prompt names it, as while it worked (an untrusted folder gives an empty cwd — PC 12-02)
                return new HookAction(id, Done(AgentKind.Antigravity, null), FallbackName: PromptName(Text(root, "lastUserInput")) ?? folder);
            default:
                return null;
        }
    }

    /// <summary>Whether a failed turn's error says the plan's quota ran out (Google's APIs say RESOURCE_EXHAUSTED / 429).</summary>
    private static bool IsQuota(string error)
        => error.Contains("RESOURCE_EXHAUSTED", StringComparison.OrdinalIgnoreCase)
           || error.Contains("quota", StringComparison.OrdinalIgnoreCase)
           || System.Text.RegularExpressions.Regex.IsMatch(error, @"\b429\b");   // not "14290" in a port or time (review 12-02)

    /// <summary>
    /// What a hook prints back to the agent. Antigravity's Stop hook must answer with a decision ("continue" would keep the agent
    /// going); every other event takes an empty object. Claude and Codex read nothing.
    /// </summary>
    public static string? Reply(string agent, string? json)
        => agent != AgentKind.Antigravity ? null
            : Parse(json) is { } root && Text(root, "hookEventName") == "Stop" ? "{\"decision\":\"allow\"}"
            : "{}";

    /// <summary>A prompt shortened to a pill-sized name: first line, collapsed spaces, at most 40 characters. Null if empty.</summary>
    public static string? PromptName(string? prompt)
    {
        var line = (prompt ?? string.Empty).Split('\n')[0].Trim();
        line = string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (line.Length == 0)
        {
            return null;
        }

        if (line.Length <= 40)
        {
            return line;
        }

        var cut = char.IsHighSurrogate(line[38]) ? 38 : 39;   // never split an emoji in half
        return line[..cut].TrimEnd() + "…";
    }

    public static HookAction? FromCodex(string? json)
    {
        if (Parse(json) is not { } root || Text(root, "type") != "agent-turn-complete")
        {
            return null;
        }

        var id = IdFor(AgentKind.Codex, Text(root, "thread-id") ?? Text(root, "turn-id"));
        return new HookAction(id, Done(AgentKind.Codex, FolderName(Text(root, "cwd"))));
    }

    /// <summary>
    /// Whether a Notification asks the person something. Newer Claude Code versions say which kind it is — only a permission prompt or
    /// a question (elicitation) needs an answer; others (e.g. auth_success) would have left a 6-hour orange (code review 10-01).
    /// Without the field (older versions) every non-idle notification counts, as before.
    /// </summary>
    private static bool NeedsAnswer(JsonObject root)
        => Text(root, "notification_type") is not { } type || type is "permission_prompt" or "elicitation_dialog" or "elicitation_url_dialog";

    /// <summary>Whether this is a waiting-for-input notice. Newer versions use notification_type, older ones the message text.</summary>
    private static bool IsIdle(JsonObject root)
        => Text(root, "notification_type") is { } type
            ? type == "idle_prompt"
            : (Text(root, "message") ?? string.Empty).Contains("waiting for your input", StringComparison.OrdinalIgnoreCase);

    private static ActivityState Done(string agent, string? folder) => new()
    {
        RawKind = ActivityState.KindAgentDone,
        Agent = agent,
        Name = folder,
        State = "done",
    };

    /// <summary>An id usable as a file name. Just the agent name if there is no session id.</summary>
    public static string IdFor(string agent, string? session)
    {
        // Codex desktop threads opened close together can share the first eight digits of their time-based IDs.
        if (agent == AgentKind.Codex && Guid.TryParseExact(session, "D", out var thread))
        {
            return $"codex_{thread:N}";
        }

        var clean = new string((session ?? string.Empty).Where(char.IsAsciiLetterOrDigit).Take(8).ToArray());
        return clean.Length == 0 ? $"{agent}_agent" : $"{agent}_{clean}";
    }

    /// <summary>Last component of the working folder (what the island shows). Null if absent.</summary>
    public static string? FolderName(string? cwd)
    {
        if (string.IsNullOrWhiteSpace(cwd))
        {
            return null;
        }

        var trimmed = cwd.TrimEnd('/', '\\');
        var cut = trimmed.LastIndexOfAny(['/', '\\']);
        var name = cut >= 0 ? trimmed[(cut + 1)..] : trimmed;
        return name.Length == 0 ? trimmed : name;
    }

    private static JsonObject? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonObject root, string key)
    {
        try
        {
            return root[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
        }
        catch (InvalidOperationException)
        {
            return null;   // half an emoji: not a text .NET can hold, and no reason to drop the whole event (review 12-25)
        }
    }
}
