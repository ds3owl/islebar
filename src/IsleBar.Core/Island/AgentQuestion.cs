using System.Text.Json;

namespace IsleBar.Core.Island;

/// <summary>The tool call a hook reports as finished.</summary>
/// <param name="Id">Its <c>tool_use_id</c>.</param>
/// <param name="Took">How long it ran, without the wait for a permission prompt (<c>duration_ms</c>). Null if not told.</param>
public sealed record HookCall(string? Id, TimeSpan? Took);

/// <summary>
/// Whether a question Claude Code asked is still unanswered. One session's hooks also report what its subagents do, so while one
/// agent waited for an answer, every tool call of another one turned the orange "needs an answer" back into "working", and the
/// main conversation ending its turn turned it into a green "done" (recorded with Claude Code 2.1.355 on 12-23). The notification
/// doesn't say who asked. The session's records do: a call that waits for an answer is written down before the question and has no
/// result yet. Subagents have records of their own, <c>&lt;session&gt;/subagents/agent-&lt;id&gt;.jsonl</c> next to the session's.
/// <para>Only what the records prove keeps the question up. Without records (older versions) it is false: the state changes as it always did.</para>
/// </summary>
public static class AgentQuestion
{
    /// <summary>The end of each record that is read. A waiting agent writes nothing more, so its call is near the end.</summary>
    private const int TailBytes = 512 * 1024;

    /// <summary>
    /// The end that is read of a record nobody wrote to for longer than <see cref="Window"/> before the question. All that counts there
    /// is a call that still waits, and that is the last thing in it. Read in full, the records of every agent of the last hours made
    /// each hook of a session with dozens of them take ten times as long while a question was open (measured 12-26).
    /// </summary>
    private const int OldTailBytes = 64 * 1024;

    /// <summary>So many records at most of those written last, and as many again of those written last before the question.</summary>
    private const int MaxRecords = 32;

    /// <summary>
    /// Claude Code tells of a question only after it has waited "about six seconds" (hooks reference; 5.5 s or more in nine recorded
    /// ones). A call made later than this before the question went up isn't the one that asks.
    /// </summary>
    private static readonly TimeSpan PromptWait = TimeSpan.FromSeconds(5);

    /// <summary>A call this much older than the question isn't what was asked about (the prompt comes seconds after the call).</summary>
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    /// <summary>
    /// A command that waited for its turn begins as soon as the one before it has ended. The time between the two is that of the hooks
    /// in between. After a longer one it waited for something else: the answer.
    /// </summary>
    private static readonly TimeSpan TurnGap = TimeSpan.FromSeconds(5);

    /// <summary>
    /// A question that waited behind another call comes up when that one is over, and Claude Code tells of it some seconds later. With
    /// all of <see cref="Window"/> here, a call that was cut off long ago counted as waiting again (second review 12-26).
    /// </summary>
    private static readonly TimeSpan NextUp = TimeSpan.FromMinutes(2);

    /// <summary>Calls that last as long as the agents they started. They don't ask anything themselves.</summary>
    private static readonly HashSet<string> Containers = new(StringComparer.Ordinal) { "Agent", "Task", "Workflow", "TaskOutput" };

    /// <summary>What <see cref="Review"/> gives when nothing is left to show: the item is cleared.</summary>
    public static readonly ActivityState Gone = new();

    private sealed class Call
    {
        public DateTimeOffset At;
        public string Name = string.Empty;
        public string? Subagent;      // null = the main conversation
        public DateTimeOffset? Result;
        public bool Refused;
    }

    /// <param name="transcript">The session's own record.</param>
    /// <param name="askedAt">When the question went up.</param>
    /// <param name="finished">The call that has just finished, if that is what the hook reports.</param>
    /// <param name="mainEnded">The main conversation's turn is over, so only a subagent can be the one that waits.</param>
    public static bool StillOpen(string? transcript, DateTimeOffset askedAt, HookCall? finished, DateTimeOffset now, bool mainEnded = false)
    {
        if (string.IsNullOrWhiteSpace(transcript) || !File.Exists(transcript))
        {
            return false;
        }

        var calls = new Dictionary<string, Call>(StringComparer.Ordinal);
        var ended = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);   // subagent → when the session was told it stopped
        try
        {
            ReadAll(transcript, askedAt - ActivityStore.WorkingLinger, askedAt, calls, ended);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        var waiting = Waits(calls, ended, askedAt, finished?.Id, mainEnded);

        // The answered call: made before the question, and it started running only after it. A call that was already running when
        // the question went up belongs to another agent. So does one made just before it, if an older one still waits: a quick read
        // that was under way at that moment looked like the answer (a real session, 12-23), and one that only waited for its turn.
        if (finished?.Id is { } id && calls.TryGetValue(id, out var done) && done.At < askedAt
            && (finished.Took is not { } took || now - took >= askedAt)
            && (done.At <= askedAt - PromptWait || !waiting)
            && !(waiting && WaitedItsTurn(calls, done, askedAt, now - (finished.Took ?? TimeSpan.Zero))))
        {
            return false;
        }

        if (SaidNo(calls, askedAt))
        {
            return false;   // answered with "no": the call never runs, so no hook reports it
        }

        return waiting;
    }

    /// <summary>
    /// A new question of a session. What is known about the turn it belongs to goes with it: from the question's own time on, an Esc of a
    /// moment before no longer counted, and the pill showed "working" for hours after the answer (review 12-25).
    /// </summary>
    public static void CarryTurn(ActivityState question, ActivityState? current)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (AgentNotices.IsStanding(current, DateTimeOffset.UtcNow))
        {
            // the turn has failed and a subagent that runs on asks: the failure isn't over, it comes back after the answer
            (question.Ended, question.Failed) = (true, current);
            return;
        }

        if (current?.Kind is not (ActivityKind.AgentWorking or ActivityKind.AgentPermission))
        {
            question.Idle = true;   // the turn is over ("done") or was stopped (no item any more): an agent in the background asks
            return;
        }

        (question.T0, question.Ended, question.Idle, question.Failed) = (current.TurnStart, current.Ended, current.Idle, current.Failed);
        if (current.Kind == ActivityKind.AgentPermission)
        {
            question.McpForm = null;   // the item stands for two questions now: the answer to a form may leave the other one open
        }
    }

    /// <summary>What the item turns into with its question answered: working on, or how the main conversation's turn ended meanwhile.</summary>
    public static ActivityState Answered(ActivityState asking)
    {
        ArgumentNullException.ThrowIfNull(asking);
        var now = DateTimeOffset.UtcNow;
        if (asking.Failed is { } failed)
        {
            return AgentNotices.ShownAfter(failed, now);
        }

        // Also after the person stopped the main conversation: the agent that asked works on in the background, and its report
        // begins the turn that ends in "done". Saying "done" here rang the chime for work that was still going (review 12-26).
        var next = asking.Copy();
        next.Idle = asking.Ended == true ? true : asking.Idle;   // for the next question of the agent that works on
        (next.Ended, next.Asked, next.McpForm) = (null, null, null);
        (next.RawKind, next.State, next.T0) = (ActivityState.KindAgentWorking, "run",
            asking.Ended == true ? now.ToUnixTimeMilliseconds() / 1000.0 : asking.TurnStart);
        return next;
    }

    /// <summary>
    /// The item after the main conversation did something while a subagent's question stays open. A failed turn used to replace the
    /// question, which nobody then saw (review 12-25). Null = nothing changes.
    /// </summary>
    /// <param name="next">What the hook would have written without the question.</param>
    public static ActivityState? Kept(ActivityState asking, ActivityState? next)
    {
        ArgumentNullException.ThrowIfNull(asking);
        var kept = Rewritten(asking);
        if (next is { Kind: ActivityKind.Notice })
        {
            (kept.Ended, kept.Failed) = (true, next);   // the turn failed: shown once the question is answered
            return kept;
        }

        if (next is { Kind: ActivityKind.AgentWorking } && (asking.Ended == true || asking.Idle == true))
        {
            (kept.Ended, kept.Idle, kept.Failed, kept.T0) = (null, null, null, next.T0);   // the next turn has begun
            return kept;
        }

        if (next is { Kind: ActivityKind.AgentDone } && asking.Idle != true)
        {
            kept.Idle = true;   // the turn ended as it should: without the agent that asks, nobody works any more (see Review)
            return kept;
        }

        return null;
    }

    /// <summary>
    /// The item after the person stopped the main conversation's turn (Esc). Null = clear it.
    /// A question that was up before the stop is over. In a terminal, Esc on the main conversation's own question refuses it and stops
    /// the turn; Esc on the question of an agent in the background refuses only that call and stops nothing, so a stop that came after
    /// one means it had been answered: its command was allowed and still runs. Keeping it left "needs you" on until that command ended
    /// (review 12-26). Known limit: a second question that was queued behind the refused one is still open then. The records can't tell
    /// it from a command that was allowed and still runs, so it isn't shown until its agent asks again.
    /// A question that came after the stop is from an agent in the background, which runs on, and stays (review 12-25) — if the
    /// records prove it is one: an agent the conversation was waiting for stops with it.
    /// </summary>
    /// <param name="stoppedAt">When the turn was stopped.</param>
    public static ActivityState? Stopped(ActivityState current, DateTimeOffset stoppedAt, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (current.Kind != ActivityKind.AgentPermission || (current.Failed is null && current.AskedAt <= stoppedAt)
            || !StillOpen(current.Transcript, current.AskedAt, null, now, mainEnded: true)
            || WaitedForAgents(current.Transcript!, current.AskedAt))
        {
            return null;
        }

        var kept = Rewritten(current);
        kept.Ended = true;
        return kept;
    }

    /// <summary>
    /// The item after a look at the records alone, for an answer no hook reports: "no" with a word to Claude, which then thinks or writes
    /// on without a tool call (review 12-25), and the end of an agent: with all of them stopped at once (Ctrl+X Ctrl+K) nobody is left to
    /// answer. Null = nothing changed. <see cref="Gone"/> = clear the item: the agent that asked was stopped and the main conversation
    /// doesn't work either, so no hook would ever end a "working" (it stayed for up to six hours).
    /// </summary>
    /// <param name="looked">When the records were last looked at for this: only what was written since is news.</param>
    /// <exception cref="IOException">A record can't be read right now: look again later.</exception>
    public static ActivityState? Review(ActivityState asking, DateTimeOffset looked)
    {
        ArgumentNullException.ThrowIfNull(asking);
        if (asking.Kind != ActivityKind.AgentPermission || string.IsNullOrWhiteSpace(asking.Transcript) || !File.Exists(asking.Transcript))
        {
            return null;
        }

        var askedAt = asking.AskedAt;
        var calls = new Dictionary<string, Call>(StringComparer.Ordinal);
        var ended = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        ReadAll(asking.Transcript, looked > askedAt ? looked - TimeSpan.FromSeconds(1) : askedAt, askedAt, calls, ended, mainAnyway: false);
        if (asking.Ended == true ? calls.Count == 0 && ended.Count == 0 : !SaidNo(calls, askedAt) && !ended.Values.Any(at => at > askedAt))
        {
            return null;
        }

        calls.Clear();
        ended.Clear();
        ReadAll(asking.Transcript, askedAt - ActivityStore.WorkingLinger, askedAt, calls, ended);
        if (Waits(calls, ended, askedAt, null, asking.Ended == true))
        {
            return null;
        }

        // Idle can be wrong: the person closed the item, or a Stop hook of theirs made Claude go on after a "done". A call that runs shows it.
        var mainWorks = asking.Ended != true && calls.Values.Any(c => c.Subagent is null && c.Result is null && c.At > askedAt - Window);
        return asking.Failed is null && !mainWorks && (asking.Ended == true || asking.Idle == true) && AskerIsOver(calls, ended, askedAt)
            ? Gone : Answered(asking);
    }

    /// <summary>A copy to write over the state: the time of the question was that of the file.</summary>
    private static ActivityState Rewritten(ActivityState asking)
    {
        var kept = asking.Copy();
        kept.Asked ??= asking.UpdatedAt.ToUnixTimeMilliseconds() / 1000.0;
        return kept;
    }

    /// <summary>Whether a call waits that can have asked the question.</summary>
    private static bool Waits(Dictionary<string, Call> calls, Dictionary<string, DateTimeOffset> ended, DateTimeOffset askedAt, string? finished, bool mainEnded)
        => calls.Any(c => c.Key != finished && c.Value.Result is null
            && CanHaveAsked(calls, c.Value, askedAt, finished)
            && !(mainEnded && c.Value.Subagent is null)
            && !AgentIsOver(c.Value, ended));

    private static bool CanHaveAsked(Dictionary<string, Call> calls, Call call, DateTimeOffset askedAt, string? finished = null)
        => call.At <= askedAt - PromptWait && !Containers.Contains(call.Name)
            && (call.At > askedAt - Window || WaitedBehind(calls, call, askedAt, finished));

    /// <summary>
    /// Whether a call older than <see cref="Window"/> may have come to its question only now: Claude Code shows one question at a time, and
    /// the commands of one message run one after the other. A call made before it must then have ended lately (or be the one that has just
    /// <paramref name="finished"/>): the first question was answered after a quarter of an hour, and the second one behind it went out
    /// unseen (review 12-26). Without such a call it was cut off, or it was allowed and still runs. A call that has ended lately itself
    /// counts too: it can be the one that got the answer.
    /// </summary>
    private static bool WaitedBehind(Dictionary<string, Call> calls, Call call, DateTimeOffset askedAt, string? finished)
        => calls.Any(c => c.Value.At <= call.At && !Containers.Contains(c.Value.Name)
            && (c.Key == finished || c.Value.Result > askedAt - NextUp));

    /// <summary>
    /// Whether this call can't have asked, because it only waited for its turn: the commands of one message run one after the other, and
    /// the one before it still ran when the question went up. The second of two builds looked like the answer to another agent's question,
    /// which then went out for good (review 12-26). Not one that began later than <see cref="TurnGap"/> after the other had ended: a page
    /// of the same message that finished loading while the question was up didn't make the allowed call wait.
    /// </summary>
    /// <param name="started">When it began to run. Calls that run side by side (reading, searching) don't wait for each other.</param>
    private static bool WaitedItsTurn(Dictionary<string, Call> calls, Call done, DateTimeOffset askedAt, DateTimeOffset started)
        => calls.Values.Any(c => c != done && c.Subagent == done.Subagent && c.At <= done.At && !Containers.Contains(c.Name)
            && c.Result > askedAt && c.Result <= started && started - c.Result <= TurnGap);

    /// <summary>Whether the agent that made this call has ended since.</summary>
    private static bool AgentIsOver(Call call, Dictionary<string, DateTimeOffset> ended)
        => call.Subagent is { } agent && ended.TryGetValue(agent, out var stopped) && stopped > call.At;

    /// <summary>Whether the agent that asked has ended. All that can have asked must have: one that got its answer works on.</summary>
    private static bool AskerIsOver(Dictionary<string, Call> calls, Dictionary<string, DateTimeOffset> ended, DateTimeOffset askedAt)
    {
        var askers = calls.Values.Where(c => c.Subagent is not null && CanHaveAsked(calls, c, askedAt) && (c.Result is null || c.Result > askedAt)).ToList();
        return askers.Count > 0 && askers.All(c => AgentIsOver(c, ended));
    }

    private static bool SaidNo(Dictionary<string, Call> calls, DateTimeOffset askedAt)
        => calls.Values.Any(c => c.Refused && c.At < askedAt && c.Result > askedAt);

    /// <summary>Whether the main conversation was waiting for agents of its own when the question went up. One in the background has a result at once.</summary>
    private static bool WaitedForAgents(string transcript, DateTimeOffset askedAt)
    {
        var calls = new Dictionary<string, Call>(StringComparer.Ordinal);
        try
        {
            Read(transcript, null, calls, new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }

        return calls.Values.Any(c => Containers.Contains(c.Name) && c.At < askedAt && (c.Result is null || c.Result > askedAt));
    }

    /// <summary>Reads the session's record and those of its subagents written since then.</summary>
    /// <param name="mainAnyway">Read the session's own record even if it wasn't.</param>
    private static void ReadAll(string transcript, DateTimeOffset since, DateTimeOffset askedAt, Dictionary<string, Call> calls,
        Dictionary<string, DateTimeOffset> ended, bool mainAnyway = true)
    {
        if (mainAnyway || File.GetLastWriteTimeUtc(transcript) > since.UtcDateTime)
        {
            Read(transcript, null, calls, ended);
        }

        var old = (askedAt - Window).UtcDateTime;
        foreach (var record in SubagentRecords(transcript, since, askedAt))
        {
            var name = Path.GetFileNameWithoutExtension(record.Name);
            var agent = name.StartsWith("agent-", StringComparison.Ordinal) ? name["agent-".Length..] : name;
            if (record.LastWriteTimeUtc > old)
            {
                Read(record.FullName, agent, calls, ended);
                continue;
            }

            try
            {
                Read(record.FullName, agent, calls, ended, OldTailBytes);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // an old record that can't be read is left out, as all of them were before: it must not end the question
            }
        }
    }

    private static List<FileInfo> SubagentRecords(string transcript, DateTimeOffset since, DateTimeOffset askedAt)
    {
        var folder = Path.Combine(Path.GetDirectoryName(transcript) ?? string.Empty, Path.GetFileNameWithoutExtension(transcript), "subagents");
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var records = new DirectoryInfo(folder).EnumerateFiles("*.jsonl", SearchOption.AllDirectories)
            .Where(f => f.LastWriteTimeUtc > since.UtcDateTime)
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ToList();

        // An agent that waits has written nothing since the question. Where dozens of others work on, it isn't among the newest (review 12-26).
        return records.Take(MaxRecords)
            .Union(records.Where(f => f.LastWriteTimeUtc <= askedAt.UtcDateTime).Take(MaxRecords))
            .ToList();
    }

    private static void Read(string record, string? subagent, Dictionary<string, Call> calls, Dictionary<string, DateTimeOffset> ended,
        int tail = TailBytes)
    {
        using var stream = new FileStream(record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        stream.Seek(Math.Max(0, stream.Length - tail), SeekOrigin.Begin);
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            // most lines are conversation content and need not be parsed
            var stopped = line.Contains("\"queue-operation\"", StringComparison.Ordinal);
            if (!stopped && !line.Contains("\"tool_use\"", StringComparison.Ordinal) && !line.Contains("\"tool_result\"", StringComparison.Ordinal))
            {
                continue;
            }

            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object || Text(root, "type") is not { } type
                    || !DateTimeOffset.TryParse(Text(root, "timestamp"), System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AssumeUniversal, out var at))
                {
                    continue;
                }

                if (type == "queue-operation")
                {
                    if (Between(Text(root, "content"), "<task-id>", "</task-id>") is { } agent)
                    {
                        ended[agent] = at;
                    }
                }
                else if (type is "assistant" or "user" && root.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.Object
                         && message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
                {
                    foreach (var part in content.EnumerateArray())
                    {
                        ReadPart(part, root, at, subagent, calls);
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                // the first line may be cut in half, the last one half written; the latter: half an emoji in it (review 12-25)
            }
        }
    }

    private static void ReadPart(JsonElement part, JsonElement line, DateTimeOffset at, string? subagent, Dictionary<string, Call> calls)
    {
        if (part.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        switch (Text(part, "type"))
        {
            case "tool_use" when Text(part, "id") is { } id:
                calls[id] = new Call { At = at, Name = Text(part, "name") ?? string.Empty, Subagent = subagent };
                break;
            case "tool_result" when Text(part, "tool_use_id") is { } id && calls.TryGetValue(id, out var call):
                call.Result = at;
                // Claude Code says why a call didn't run; before that field existed only the sentence it gave the model did
                call.Refused = Text(line, "toolDenialKind") is { } kind ? kind == "user-rejected"
                    : part.TryGetProperty("is_error", out var error) && error.ValueKind == JsonValueKind.True
                      && Text(part, "content")?.Contains("The tool use was rejected", StringComparison.Ordinal) == true;
                break;
        }
    }

    private static string? Text(JsonElement element, string key)
        => element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? Between(string? text, string open, string close)
    {
        var from = text?.IndexOf(open, StringComparison.Ordinal) ?? -1;
        if (from < 0)
        {
            return null;
        }

        from += open.Length;
        var to = text!.IndexOf(close, from, StringComparison.Ordinal);
        return to > from ? text[from..to] : null;
    }
}
