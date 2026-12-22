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

    private const int MaxRecords = 32;

    /// <summary>
    /// Claude Code tells of a question only after it has waited "about six seconds" (hooks reference; 5.5 s or more in nine recorded
    /// ones). A call made later than this before the question went up isn't the one that asks.
    /// </summary>
    private static readonly TimeSpan PromptWait = TimeSpan.FromSeconds(5);

    /// <summary>A call this much older than the question isn't what was asked about (the prompt comes seconds after the call).</summary>
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    /// <summary>Calls that last as long as the agents they started. They don't ask anything themselves.</summary>
    private static readonly HashSet<string> Containers = new(StringComparer.Ordinal) { "Agent", "Task", "Workflow", "TaskOutput" };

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
    public static bool StillOpen(string? transcript, DateTimeOffset askedAt, HookCall? finished, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(transcript) || !File.Exists(transcript))
        {
            return false;
        }

        var calls = new Dictionary<string, Call>(StringComparer.Ordinal);
        var ended = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);   // subagent → when the session was told it stopped
        try
        {
            Read(transcript, null, calls, ended);
            foreach (var record in SubagentRecords(transcript, askedAt - Window))
            {
                var name = Path.GetFileNameWithoutExtension(record);
                Read(record, name.StartsWith("agent-", StringComparison.Ordinal) ? name["agent-".Length..] : name, calls, ended);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        var waiting = calls.Any(c => c.Key != finished?.Id && c.Value.Result is null
            && c.Value.At <= askedAt - PromptWait && c.Value.At > askedAt - Window
            && !Containers.Contains(c.Value.Name)
            && !(c.Value.Subagent is { } agent && ended.TryGetValue(agent, out var stopped) && stopped > c.Value.At));

        // The answered call: made before the question, and it started running only after it. A call that was already running when
        // the question went up belongs to another agent. So does one made just before it, if an older one still waits: a quick read
        // that was under way at that moment looked like the answer (a real session, 12-23).
        if (finished?.Id is { } id && calls.TryGetValue(id, out var done) && done.At < askedAt
            && (finished.Took is not { } took || now - took >= askedAt)
            && (done.At <= askedAt - PromptWait || !waiting))
        {
            return false;
        }

        if (calls.Values.Any(c => c.Refused && c.At < askedAt && c.Result > askedAt))
        {
            return false;   // answered with "no": the call never runs, so no hook reports it
        }

        return waiting;
    }

    private static IEnumerable<string> SubagentRecords(string transcript, DateTimeOffset since)
    {
        var folder = Path.Combine(Path.GetDirectoryName(transcript) ?? string.Empty, Path.GetFileNameWithoutExtension(transcript), "subagents");
        return !Directory.Exists(folder) ? []
            : new DirectoryInfo(folder).EnumerateFiles("*.jsonl", SearchOption.AllDirectories)
                .Where(f => f.LastWriteTimeUtc > since.UtcDateTime)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Take(MaxRecords)
                .Select(f => f.FullName)
                .ToList();
    }

    private static void Read(string record, string? subagent, Dictionary<string, Call> calls, Dictionary<string, DateTimeOffset> ended)
    {
        using var stream = new FileStream(record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        stream.Seek(Math.Max(0, stream.Length - TailBytes), SeekOrigin.Begin);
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
            catch (JsonException)
            {
                // the first line may be cut in half, the last one half written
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
