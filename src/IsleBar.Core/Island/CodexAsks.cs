using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace IsleBar.Core.Island;

/// <summary>A question one of a Codex session's agents asked and that isn't known to be answered. Kept in the session's state.</summary>
public sealed class CodexAsk
{
    /// <summary>The subagent that asked. Null = the main conversation.</summary>
    [JsonPropertyName("agent")]
    public string? Agent { get; set; }

    /// <summary>What it wants to run, as a fingerprint (the command itself is nobody else's business).</summary>
    [JsonPropertyName("call")]
    public string? Call { get; set; }

    /// <summary>When it asked (Unix seconds).</summary>
    [JsonPropertyName("at")]
    public double At { get; set; }

    /// <summary>The session record of the agent that asked.</summary>
    [JsonPropertyName("record")]
    public string? Record { get; set; }

    /// <summary>Codex's own reviewer answers it, not the person.</summary>
    [JsonPropertyName("auto")]
    public bool Auto { get; set; }
}

/// <summary>What an agent's record says about one of its questions.</summary>
public enum CodexAnswer
{
    /// <summary>The record can't tell.</summary>
    Unknown,

    /// <summary>A call made before the question still has no result.</summary>
    Waiting,

    /// <summary>
    /// The question came from a script ("exec" cell) that runs on after its call already got the result "still running". It may be
    /// waiting for the answer or, with the answer given, for its command.
    /// </summary>
    InScript,

    /// <summary>Refused, allowed and finished, or given up.</summary>
    Answered,
}

/// <summary>What a Codex hook reports, and which agent of the session it is about.</summary>
public sealed record CodexEvent(string Name, string? Agent, string? Call, string? Record);

/// <summary>
/// Who still waits for an answer in a Codex session. Hooks of subagents carry the main conversation's <c>session_id</c> plus an
/// <c>agent_id</c>, so all agents of a session share one item: any other agent's finished command turned the orange "needs an
/// answer" off, and a new subagent's instructions replaced the item's name and record (reproduced with Codex 0.179 on 12-25).
/// Every open question is therefore kept with the agent that asked it, and only that agent going on, or its record, closes it:
/// a refused call and a stopped turn fire no hook.
/// </summary>
public static class CodexAsks
{
    /// <summary>
    /// With automatic review Codex answers its own questions (888 on one PC: 4 s in the middle, 14 s at most), so they don't light
    /// the orange. One still open after this long has gone to the person after all. The time also covers a command that was
    /// approved and runs on: Codex writes a result down after 30 s at the latest.
    /// </summary>
    public static readonly TimeSpan ReviewWait = TimeSpan.FromSeconds(60);

    /// <summary>
    /// While a question is on the screen Codex holds back the results of that agent's scripts (since July 2026), so a result that comes
    /// later means it was answered. Not one from the first moments: the hooks run before the question is put up, and may take this long.
    /// </summary>
    private static readonly TimeSpan HooksTake = TimeSpan.FromSeconds(10);

    /// <summary>How the result of a script starts, whatever became of it: "Script running…", "completed", "failed", "terminated".</summary>
    private const string ScriptResult = "Script ";

    private const string RunsOn = "Script running with cell ID ";

    private const int TailBytes = 512 * 1024;
    private const int ReviewerSearchBytes = 16 * 1024 * 1024;   // one long turn's record between two "turn_context" lines: 8 MB seen

    /// <summary>The session's state after a hook. Null = leave it as it is.</summary>
    /// <param name="action">The hook's action; its <see cref="HookAction.Codex"/> says who it is about.</param>
    /// <param name="current">The session's state now.</param>
    /// <param name="answer">What the asking agent's record says about a question.</param>
    /// <param name="autoReviewed">Whether the session with this record has its questions reviewed automatically.</param>
    public static ActivityState? After(HookAction action, ActivityState? current, DateTimeOffset now,
        Func<CodexAsk, CodexAnswer>? answer = null, Func<string?, bool>? autoReviewed = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Codex is not { } e || action.Write is not { } write)
        {
            return action.Write;
        }

        answer ??= AnswerTo;
        var asks = current?.Asks ?? [];
        switch (e.Name)
        {
            case "UserPromptSubmit":
                write.Asks = OrNull(asks.Where(a => a.Agent is not null && answer(a) is CodexAnswer.Waiting or CodexAnswer.InScript));
                return write.Asks?.Any(a => !a.Auto) == true ? Asking(write) : write;

            case "PermissionRequest":
            {
                var ask = new CodexAsk { Agent = e.Agent, Call = e.Call, At = Seconds(now), Record = e.Record, Auto = (autoReviewed ?? IsAutoReviewed)(e.Record) };
                List<CodexAsk> open = [.. asks.Where(a => !IsSame(a, e) && Waits(a)), ask];
                if (open.All(a => a.Auto))
                {
                    if (current?.Kind is not (ActivityKind.AgentWorking or ActivityKind.AgentPermission))
                    {
                        return null;   // a subagent that works on after the session said "done"
                    }

                    if (current.Kind == ActivityKind.AgentPermission)
                    {
                        return Without(current, open, now);   // done, not working, if the main turn has ended (review 12-25)
                    }

                    var working = current.Copy();
                    working.Asks = open;
                    return working;
                }

                write.Asks = open;
                // a subagent runs on after the main turn ended, failed or was stopped with Esc: its answer doesn't start that turn again
                write.Ended = e.Agent is null || current is { Kind: ActivityKind.AgentWorking } or { Kind: ActivityKind.AgentPermission, Ended: not true }
                    ? null : true;
                // The turn goes on, or has ended the way it had: a subagent's question written over the main one just after an Esc
                // hid that Esc, and the answer then showed "working" for hours (review 12-25).
                if (current?.Kind is ActivityKind.AgentWorking or ActivityKind.AgentPermission && write.Ended == current.Ended)
                {
                    (write.T0, write.Failed) = (current.TurnStart, current.Failed);
                }
                else if (write.Ended == true && AgentNotices.IsStanding(current, now))
                {
                    write.Failed = current;   // the turn has failed, and that isn't over: without it the answer turned the pill green
                }

                return write;
            }

            case "PostToolUse":
            {
                if (current?.Kind != ActivityKind.AgentPermission && asks.Count == 0)
                {
                    return null;   // an ordinary tool call
                }

                if (current?.Asks is null)
                {
                    write.T0 = current?.TurnStart ?? write.T0;
                    return write;   // the question was written down by an older version
                }

                if (current.Kind != ActivityKind.AgentPermission)
                {
                    if (!asks.Any(a => IsSame(a, e)))
                    {
                        return null;
                    }

                    var reviewed = current.Copy();
                    reviewed.Asks = OrNull(asks.Where(a => !IsSame(a, e)));
                    return reviewed;
                }

                var open = asks.Where(a => !IsSame(a, e) && Waits(a)).ToList();
                return open.Count == asks.Count ? null : Without(current, open, now);
            }

            case "Stop":
            {
                // the main conversation's turn can end while a subagent still waits for an answer
                var open = asks.Where(a => a.Agent is not null && !a.Auto && answer(a) != CodexAnswer.Answered).ToList();
                if (current?.Kind != ActivityKind.AgentPermission || open.Count == 0)
                {
                    return write;
                }

                var kept = current.Copy();
                kept.Asks = open;
                kept.Ended = true;
                return kept;
            }

            default:
                return write;
        }

        // An agent that goes on has had its answer, unless its record shows another call that still waits (calls made side by side).
        // About the other agents this event proves nothing.
        bool Waits(CodexAsk a) => a.Agent == e.Agent ? answer(a) is CodexAnswer.Waiting or CodexAnswer.InScript : answer(a) != CodexAnswer.Answered;
    }

    /// <summary>
    /// The session's state after a look at the records alone, for answers no hook reports: a refused command, a stopped subagent, and
    /// a question the automatic review left to the person. Null = nothing changed.
    /// </summary>
    public static ActivityState? Review(ActivityState current, DateTimeOffset now, Func<CodexAsk, CodexAnswer>? answer = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        answer ??= AnswerTo;
        if (current.Asks is not { Count: > 0 } asks)
        {
            return null;
        }

        if (current.Kind == ActivityKind.AgentPermission)
        {
            var open = asks.Where(a => answer(a) != CodexAnswer.Answered).ToList();
            return open.Count == asks.Count ? null : Without(current, open, now);
        }

        if (current.Kind == ActivityKind.AgentWorking
            && asks.Any(a => a.Auto && Seconds(now) - a.At > ReviewWait.TotalSeconds && answer(a) == CodexAnswer.Waiting))
        {
            var asking = Asking(current.Copy());
            asking.Asks = [.. asks.Where(a => answer(a) == CodexAnswer.Waiting).Select(a => new CodexAsk { Agent = a.Agent, Call = a.Call, At = a.At, Record = a.Record })];
            return asking;
        }

        return null;
    }

    /// <summary>
    /// The session's state after the person stopped the main conversation's turn (Esc). Null = clear it: nothing is running any more.
    /// A subagent runs on, so its open question stays.
    /// </summary>
    public static ActivityState? Stopped(ActivityState current, Func<CodexAsk, CodexAnswer>? answer = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        answer ??= AnswerTo;
        if (current.Kind != ActivityKind.AgentPermission
            || current.Asks?.Where(a => a.Agent is not null && !a.Auto && answer(a) != CodexAnswer.Answered).ToList() is not { Count: > 0 } open)
        {
            return null;
        }

        var kept = current.Copy();
        kept.Asks = open;
        kept.Ended = true;
        return kept;
    }

    /// <summary>
    /// The session's state after the main conversation's turn failed. An open question of a subagent stays, and the failure shows once
    /// that is answered: it used to replace the question, which nobody then saw (review 12-25).
    /// </summary>
    public static ActivityState Failed(ActivityState current, ActivityState notice, Func<CodexAsk, CodexAnswer>? answer = null)
    {
        if (Stopped(current, answer) is not { } kept)
        {
            return notice;
        }

        kept.Failed = notice;
        return kept;
    }

    /// <summary>
    /// The state with only these questions left. Without any for the person: working on, or done (or failed) if the main turn has ended.
    /// </summary>
    private static ActivityState Without(ActivityState current, IEnumerable<CodexAsk> open, DateTimeOffset now)
    {
        var left = OrNull(open);
        ActivityState next;
        if (left?.Any(a => !a.Auto) == true)
        {
            next = current.Copy();
        }
        else if (current is { Ended: true, Failed: { } failed })
        {
            next = AgentNotices.ShownAfter(failed, now);
            left = null;
        }
        else if (current.Ended == true)
        {
            next = current.Copy();
            (next.RawKind, next.State, next.Ended, next.T0) = (ActivityState.KindAgentDone, "done", null, null);
            left = null;
        }
        else
        {
            // the turn's own start stays: from "now" on, an Esc of a moment ago no longer counted (review 12-25)
            next = current.Copy();
            (next.RawKind, next.State, next.T0) = (ActivityState.KindAgentWorking, "run", current.TurnStart);
        }

        next.Asks = left;
        return next;
    }

    private static ActivityState Asking(ActivityState state)
    {
        (state.RawKind, state.State) = (ActivityState.KindAgentPermission, "run");
        return state;
    }

    private static bool IsSame(CodexAsk ask, CodexEvent e) => ask.Agent == e.Agent && ask.Call == e.Call;

    private static List<CodexAsk>? OrNull(IEnumerable<CodexAsk> asks) => asks.ToList() is { Count: > 0 } list ? list : null;

    private static double Seconds(DateTimeOffset at) => at.ToUnixTimeMilliseconds() / 1000.0;

    /// <summary>
    /// A fingerprint of a tool call that is the same in the question and in the report of the finished call. The question's input has
    /// extra fields (the reason, the permission it asks for), so for commands and patches only the command counts.
    /// </summary>
    public static string? CallOf(string? tool, JsonNode? input)
    {
        if (tool is null && input is null)
        {
            return null;
        }

        string? what;
        try
        {
            what = (input as JsonObject)?["command"] is JsonValue v && v.TryGetValue<string>(out var command) ? command : input?.ToJsonString();
        }
        catch (InvalidOperationException)
        {
            what = null;   // half an emoji in it — in the question as in the report
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(tool + "\n" + what)))[..16];
    }

    /// <summary>
    /// What the asking agent's record says about the question. Codex's newer models run every command from a script, whose call gets a
    /// result after about a second ("Script running with cell ID 5") while the script goes on and may only then ask.
    /// </summary>
    public static CodexAnswer AnswerTo(CodexAsk ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        if (string.IsNullOrEmpty(ask.Record) || !File.Exists(ask.Record))
        {
            return CodexAnswer.Unknown;
        }

        var asked = DateTimeOffset.FromUnixTimeMilliseconds((long)(ask.At * 1000));
        var waiting = new HashSet<string>(StringComparer.Ordinal);
        var before = new HashSet<string>(StringComparer.Ordinal);    // calls made before the question: only their scripts can have asked it
        var scripts = new HashSet<string>(StringComparer.Ordinal);   // cell IDs of those that run on
        var waitsFor = new Dictionary<string, string>(StringComparer.Ordinal);   // a "wait" call -> the cell it looks at
        var starts = new HashSet<string>(StringComparer.Ordinal);    // calls that start a script
        var known = false;
        try
        {
            using var stream = new FileStream(ask.Record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Seek(Math.Max(0, stream.Length - TailBytes), SeekOrigin.Begin);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (reader.ReadLine() is { } line)
            {
                // most lines are conversation content and need not be parsed
                if (!line.Contains("_call\"", StringComparison.Ordinal) && !line.Contains("_call_output\"", StringComparison.Ordinal)
                    && !line.Contains("\"declined\"", StringComparison.Ordinal) && !line.Contains("\"turn_aborted\"", StringComparison.Ordinal)
                    && !line.Contains("\"task_", StringComparison.Ordinal))
                {
                    continue;
                }

                if (Payload(line) is not { } payload)
                {
                    continue;
                }

                var type = Text(payload["type"]) ?? string.Empty;
                var at = AgentRecord.LineTime(line);
                var after = at > asked;
                if (type is "task_started" or "task_complete" or "turn_aborted")
                {
                    if (after)
                    {
                        return CodexAnswer.Answered;
                    }

                    waiting.Clear();
                    if (type == "turn_aborted")
                    {
                        scripts.Clear();
                    }
                }
                else if (type == "item_completed")
                {
                    if (after && payload["item"] is JsonObject item && Text(item["status"]) == "declined" && IsAbout(ask, item))
                    {
                        return CodexAnswer.Answered;
                    }
                }
                else if (Text(payload["call_id"]) is { } call)
                {
                    if (type.EndsWith("_call_output", StringComparison.Ordinal))
                    {
                        waiting.Remove(call);
                        var said = ResultText(payload["output"]);
                        var cell = CellOf(said);
                        // A call Codex turns away at once (a mistake in its input) gets the complaint as its result, without being held
                        // back while a question is on the screen: it says nothing about the question, nor about a script (review 12-25).
                        var ran = said?.StartsWith(ScriptResult, StringComparison.Ordinal) == true;
                        if (cell is not null && (!after || before.Contains(call)))
                        {
                            scripts.Add(cell);
                        }
                        else if (cell is null && ran && waitsFor.TryGetValue(call, out var ended))
                        {
                            scripts.Remove(ended);
                        }

                        // Any script's result, also of one that ended at once: an older script nobody looks at any more kept the
                        // question open after a command that keeps running (a dev server) was allowed (review 12-25).
                        if (ran && (cell is not null || waitsFor.ContainsKey(call) || starts.Contains(call)) && at > asked + HooksTake)
                        {
                            return CodexAnswer.Answered;
                        }
                    }
                    else if (type.EndsWith("_call", StringComparison.Ordinal))
                    {
                        if (Text(payload["name"]) == "wait" && WaitedCell(payload["arguments"]) is { } looksAt)
                        {
                            waitsFor[call] = looksAt;
                        }
                        else if (type == "custom_tool_call" && Text(payload["name"]) == "exec")
                        {
                            starts.Add(call);
                        }

                        if (!after)
                        {
                            known = true;
                            waiting.Add(call);
                            before.Add(call);
                        }
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return CodexAnswer.Unknown;
        }

        return waiting.Count > 0 ? CodexAnswer.Waiting
            : scripts.Count > 0 ? CodexAnswer.InScript
            : known ? CodexAnswer.Answered
            : CodexAnswer.Unknown;
    }

    /// <summary>Whether a refused item is this question: two can be asked side by side, and refusing one says nothing about the other.</summary>
    private static bool IsAbout(CodexAsk ask, JsonObject item)
        => ask.Call is null || Text(item["type"]) != "CommandExecution" || item["command"] is not JsonArray { Count: > 0 } command
           || Text(command[^1]) is not { } script || CallOf("Bash", new JsonObject { ["command"] = script }) == ask.Call;

    /// <summary>What a call's result says first (it is a text, or a list of texts).</summary>
    private static string? ResultText(JsonNode? output)
        => output is JsonArray { Count: > 0 } parts ? Text((parts[0] as JsonObject)?["text"]) : Text(output);

    /// <summary>The cell of a script that runs on, from its call's result.</summary>
    private static string? CellOf(string? result)
        => result?.StartsWith(RunsOn, StringComparison.Ordinal) == true ? result[RunsOn.Length..].Split('\n', 2)[0].Trim() : null;

    private static string? WaitedCell(JsonNode? arguments)
    {
        try
        {
            return Text(arguments) is { } json ? Text((JsonNode.Parse(json) as JsonObject)?["cell_id"]) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Whether the latest turn in this record has its questions answered by Codex's own reviewer. False if it doesn't say.</summary>
    public static bool IsAutoReviewed(string? record)
    {
        if (string.IsNullOrEmpty(record) || !File.Exists(record))
        {
            return false;
        }

        try
        {
            using var stream = new FileStream(record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var mark = "\"turn_context\""u8;
            var end = stream.Length;
            var stop = Math.Max(0, end - ReviewerSearchBytes);
            var buffer = new byte[TailBytes];
            while (end > stop)
            {
                var from = Math.Max(stop, end - buffer.Length);
                var chunk = buffer.AsSpan(0, (int)(end - from));
                stream.Seek(from, SeekOrigin.Begin);
                stream.ReadExactly(chunk);
                for (var at = chunk.LastIndexOf(mark); at >= 0; at = chunk[..at].LastIndexOf(mark))
                {
                    if (Reviewer(LineAt(stream, from + at)) is { } reviewer)
                    {
                        return reviewer is "auto_review" or "guardian_subagent";
                    }
                }

                if (from == stop)
                {
                    break;
                }

                end = from + mark.Length;   // the mark may lie across two chunks
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // not readable: asked as always
        }

        return false;
    }

    /// <summary>Codex stopped by the person (Esc, or "no, and tell Codex what to do"): the turn is over, and no Stop hook says so.</summary>
    public static bool IsStopped(string line)
        => line.Contains("\"turn_aborted\"", StringComparison.Ordinal) && Payload(line) is { } payload
           && Text(payload["type"]) == "turn_aborted" && Text(payload["reason"]) is "interrupted" or "budget_limited";

    private static string? Reviewer(string? line)
    {
        try
        {
            return line is not null && JsonNode.Parse(line) is JsonObject root && Text(root["type"]) == "turn_context"
                ? Text((root["payload"] as JsonObject)?["approvals_reviewer"]) ?? "user"
                : null;
        }
        catch (JsonException)
        {
            return null;   // the words in a conversation, not the line itself
        }
    }

    /// <summary>The whole line around a position, or null if it is too long to be a settings line.</summary>
    private static string? LineAt(FileStream stream, long at)
    {
        const int Side = 256 * 1024;
        var from = Math.Max(0, at - 512);   // the kind of a line stands at its start
        var bytes = new byte[(int)(Math.Min(stream.Length, at + Side) - from)];
        stream.Seek(from, SeekOrigin.Begin);
        stream.ReadExactly(bytes);
        var middle = (int)(at - from);
        var start = bytes.AsSpan(0, middle).LastIndexOf((byte)'\n') + 1;
        var length = bytes.AsSpan(middle).IndexOf((byte)'\n');
        return (start == 0 && from > 0) || length < 0 ? null : Encoding.UTF8.GetString(bytes, start, middle + length - start);
    }

    private static JsonObject? Payload(string line)
    {
        try
        {
            return (JsonNode.Parse(line) as JsonObject)?["payload"] as JsonObject;
        }
        catch (JsonException)
        {
            return null;   // the first line may be cut in half, the last one half written
        }
    }

    private static string? Text(JsonNode? node)
    {
        try
        {
            return node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
        }
        catch (InvalidOperationException)
        {
            return null;   // half an emoji: not a text .NET can hold
        }
    }
}
