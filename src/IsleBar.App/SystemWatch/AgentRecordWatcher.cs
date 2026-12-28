using IsleBar.Core.Island;
using IsleBar.Core.Launch;

namespace IsleBar.App.SystemWatch;

/// <summary>
/// Follows the session record of each running agent session, for what no hook reports:
/// <list type="bullet">
/// <item>Codex fires no hook when a turn fails (user 10-03) — on the usage limit the pill used to keep saying "working" — but its
/// record says so (<c>task_complete</c> with an error) and records the plan's usage windows (<c>token_count</c>). A failed turn
/// replaces the session's item with the red usage-limit or "stopped" notice, and the first time a usage window passes 90% a
/// short heads-up goes up. A turn stopped with Esc (<c>turn_aborted</c>) and a refused command fire no hook either: the item is
/// cleared, or goes back to "working" (<see cref="CodexAsks"/>).</item>
/// <item>Claude Code fires no Stop hook when the user interrupts it (Esc) — the pill said "working" for hours (review 10-03). Its
/// transcript gets "[Request interrupted by user]"; the session's item is then cleared. Nor does it fire one when a permission is
/// refused with a word to Claude: the item goes back to "working", or is cleared when the agent that asked was stopped and nothing
/// else runs (<see cref="AgentQuestion.Review"/>). A permission that was given
/// isn't even in the record before the command is through: Claude Code itself is asked (<see cref="ClaudeAnswers"/>).</item>
/// </list>
/// A session is followed while its item is "working" or "needs you". Only new bytes are read (records only grow); the first
/// read takes the end of the record, and from it only lines written after the current turn began count — an old failure or
/// interrupt further up used to come back on the next prompt (review 10-03). No slack: the turn's start, the state file and
/// the record lines all come from this PC's clock, and an interrupt is followed by the next prompt within a tenth of a second.
/// Before the item is changed its state is read again, so a hook that wrote meanwhile isn't overwritten — and what the record said
/// is kept until the item shows it or another turn has begun (<see cref="TurnEnd"/>).
/// </summary>
internal sealed class AgentRecordWatcher : NoticeWatcher
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan HeadsUpFor = TimeSpan.FromSeconds(10);
    private const int FirstReadBytes = 256 * 1024;   // when a session is first seen: enough of the end to find the latest usage

    private readonly object _gate = new();
    private readonly Dictionary<string, Followed> _followed = new(StringComparer.OrdinalIgnoreCase);
    private readonly ClaudeAnswers _answers = new();
    private Timer? _timer;

    private sealed class Followed
    {
        public long Offset;
        public byte[] Pending = [];          // the end of the last read that isn't a whole line yet (bytes: a UTF-8 character may be split)
        public bool DropFirstLine;           // started mid-file: the first piece is the tail of a line
        public IReadOnlyList<UsageWindow>? Windows;
        public DateTimeOffset? WindowsAt;      // the reading's line time: one from before the current turn is not used
        public TurnEnd? End;                   // the turn's end, read but not on the pill yet
        public DateTimeOffset Looked;          // Claude: until when the records were searched for the answer to an open question
    }

    public AgentRecordWatcher(Func<Core.Localization.LanguageStrings> strings)
        : base(strings)
    {
    }

    public override void Start() => Guard(() =>
    {
        _timer ??= new Timer(_ => Guard(Scan), null, Interval, Interval);
    });

    protected override void Stop() => _timer?.Dispose();

    private void Scan()
    {
        if (!Monitor.TryEnter(_gate))
        {
            return;
        }

        var questions = new List<OpenQuestion>();
        var unread = new List<string>();   // items that are there but couldn't be read: held by another program for a moment
        try
        {
            var store = new ActivityStore(Interop.AppPaths.StateDirectory);
            var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in Directory.EnumerateFiles(Interop.AppPaths.StateDirectory, "*.json"))
            {
                var id = Path.GetFileNameWithoutExtension(file);
                var written = File.GetLastWriteTimeUtc(file);   // before reading it — a hook rewriting it after this is noticed below
                if (!(id.StartsWith("codex_", StringComparison.OrdinalIgnoreCase) || id.StartsWith("claude_", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (store.ReadById(id) is not { } state)
                {
                    if (File.Exists(file))
                    {
                        unread.Add(id);
                    }

                    continue;
                }

                if (state.Agent is not (AgentKind.Codex or AgentKind.Claude)
                    || state.Kind is not (ActivityKind.AgentWorking or ActivityKind.AgentPermission))
                {
                    continue;
                }

                try
                {
                    // Without a record of its own only its questions are looked at: a subagent asked after the main turn was stopped
                    // with Esc, and refusing it left the orange on (review 12-25).
                    if (state.Transcript is not { Length: > 0 } record || !File.Exists(record))
                    {
                        if (state.Asks is not null)
                        {
                            Review(store, id, state, CodexAsks.Review(state, DateTimeOffset.UtcNow), () => File.GetLastWriteTimeUtc(file) == written);
                        }

                        continue;
                    }

                    live.Add(record);

                    var followed = Follow(record, state.Agent, DateTimeOffset.FromUnixTimeMilliseconds((long)(state.TurnStart * 1000)));
                    Finish(store, id, file, followed);
                    if (state.Asks is not null)
                    {
                        Review(store, id, state, CodexAsks.Review(state, DateTimeOffset.UtcNow), () => File.GetLastWriteTimeUtc(file) == written);
                    }
                    else if (state.Agent == AgentKind.Claude && state.Kind == ActivityKind.AgentPermission)
                    {
                        var looking = DateTimeOffset.UtcNow;
                        if (AgentQuestion.Review(state, followed.Looked) is { } answered)
                        {
                            Review(store, id, state, answered, () => File.GetLastWriteTimeUtc(file) == written);
                        }
                        else
                        {
                            followed.Looked = looking;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // one unreadable record must not stop the others (review 10-03); tried again next scan
                }
                finally
                {
                    // read again: the record may just have answered it
                    if (state.Agent == AgentKind.Claude && state.Kind == ActivityKind.AgentPermission)
                    {
                        if (store.ReadById(id) is not { } left)
                        {
                            if (File.Exists(file))
                            {
                                unread.Add(id);
                            }
                        }
                        else if (ActivityStore.IsAlive(left, left.UpdatedAt, DateTimeOffset.UtcNow) && OpenQuestion.In(id, left) is { } question)
                        {
                            questions.Add(question);
                        }
                    }
                }
            }

            foreach (var gone in _followed.Keys.Where(k => !live.Contains(k)).ToList())
            {
                _followed.Remove(gone);
            }
        }
        finally
        {
            Monitor.Exit(_gate);
        }

        if (_answers.Look(questions, unread) is { } ask)
        {
            ThreadPool.QueueUserWorkItem(_ => Guard(ask));   // it starts a program and waits for it
        }
    }

    /// <summary>
    /// Puts a turn's end on the pill. What counts is whether the item is still about that turn, not whether a hook wrote since the
    /// record was read. If the item can't be changed right now, the end is kept for the next look (review 12-25).
    /// </summary>
    private static void Finish(ActivityStore store, string id, string file, Followed followed)
    {
        if (followed.End is not { } end)
        {
            return;
        }

        using (StateLock.Take(id))
        {
            if (store.ReadById(id) is { } current)
            {
                if (end.Ends(current))
                {
                    var next = end.After(current, DateTimeOffset.UtcNow);
                    if (next is not null)
                    {
                        store.Write(id, next);   // a failed turn's notice replaces "working" — the next prompt turns it back into "working"
                    }
                    else if (!store.Remove(id) && File.Exists(file))
                    {
                        return;   // held by another program for a moment
                    }

                    Interop.TaskbarHost.Log($"{current.Agent}: turn {(end.Failure is null ? "interrupted" : "failed")}"
                        + (next?.Kind == ActivityKind.AgentPermission ? ", a subagent's question stays" : string.Empty));
                }
            }
            else if (File.Exists(file))
            {
                return;   // not readable at this moment
            }
        }

        followed.End = null;
    }

    /// <summary>
    /// A question that was answered without a hook saying so, or (Codex) left to the person by the automatic review.
    /// <paramref name="next"/> is the state the records call for, null if they say nothing new, <see cref="AgentQuestion.Gone"/> to
    /// clear the item.
    /// </summary>
    private static void Review(ActivityStore store, string id, ActivityState state, ActivityState? next, Func<bool> unchanged)
    {
        if (next is null)
        {
            return;
        }

        using (StateLock.Take(id))
        {
            if (!unchanged())
            {
                return;
            }

            if (ReferenceEquals(next, AgentQuestion.Gone))
            {
                if (!store.Remove(id))
                {
                    return;   // held by another program for a moment: the next look finds the same
                }
            }
            else
            {
                store.Write(id, next);
            }
        }

        Interop.TaskbarHost.Log($"{state.Agent}: {state.RawKind} -> {next.RawKind ?? "cleared"}, {next.Asks?.Count ?? 0} open (from the record)");
    }

    /// <summary>Reads what is new in a session's record.</summary>
    private Followed Follow(string record, string agent, DateTimeOffset since)
    {
        using var stream = new FileStream(record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var end = stream.Length;
        if (!_followed.TryGetValue(record, out var followed))
        {
            followed = new Followed { Offset = Math.Max(0, end - FirstReadBytes) };
            followed.DropFirstLine = followed.Offset > 0;
            _followed[record] = followed;
        }

        if (end < followed.Offset)
        {
            followed.Offset = 0;   // a new file under the same name
            followed.Pending = [];
            followed.DropFirstLine = false;
        }

        if (end == followed.Offset)
        {
            return followed;
        }

        // read exactly up to the length seen now — bytes appended meanwhile are read next time, not skipped (review 10-03)
        var fresh = new byte[end - followed.Offset];
        stream.Seek(followed.Offset, SeekOrigin.Begin);
        stream.ReadExactly(fresh);
        followed.Offset = end;

        var bytes = followed.Pending.Length == 0 ? fresh : [.. followed.Pending, .. fresh];
        var lastNewline = Array.LastIndexOf(bytes, (byte)'\n');
        if (lastNewline < 0)
        {
            followed.Pending = bytes;
            return followed;
        }

        followed.Pending = bytes[(lastNewline + 1)..];
        var lines = System.Text.Encoding.UTF8.GetString(bytes, 0, lastNewline).Split('\n');
        var first = followed.DropFirstLine ? 1 : 0;
        followed.DropFirstLine = false;
        var now = DateTimeOffset.UtcNow;
        if (agent == AgentKind.Claude)
        {
            followed.End = AgentRecord.ClaudeStop(lines.Skip(first), since, followed.End?.At) is { } interrupted ? new TurnEnd(interrupted) : null;
            return followed;
        }

        for (var i = first; i < lines.Length; i++)
        {
            var line = lines[i];
            if (CodexAsks.IsStopped(line) && AgentRecord.LineTime(line) is { } stopped && stopped > since)
            {
                followed.End = new TurnEnd(stopped);
                continue;
            }

            // only readings from this turn whose windows haven't reset count: an old one (codex resume on an old session) gave a
            // stale heads-up and an already-expired "limit reached" end time (review 11-03)
            if (AgentUsage.FreshCodexReading(line, since, now) is { } windows)
            {
                followed.Windows = windows;
                followed.WindowsAt = AgentRecord.LineTime(line);
                if (AgentUsage.ToWarnAbout(windows) is { } high
                    && AgentUsage.FirstWarning(Path.Combine(Interop.AppPaths.DataDirectory, "usage_warned.txt"), AgentKind.Codex, high))
                {
                    Board.Flash("codex-usage", AgentNotices.UsageHigh(AgentKind.Codex, high.Percent, high.ResetsAt, Text, now), HeadsUpFor, now);
                }
            }
            else if (AgentUsage.CodexFailureFrom(line) is { } failure && (AgentRecord.LineTime(line) ?? now) is var failed && failed > since)
            {
                var notice = failure.UsageLimit
                    ? AgentNotices.UsageLimit(AgentKind.Codex, AgentUsage.ResetOfFullest(followed.WindowsAt is not { } read || read > since ? followed.Windows : null, now), Text, now)   // no usable reading: an hour
                    : AgentNotices.Stopped(AgentKind.Codex, failure.Reason, Text, now);
                followed.End = new TurnEnd(failed, notice);
                Interop.TaskbarHost.Log($"codex: the record says the turn failed ({(failure.UsageLimit ? "usage limit" : failure.Reason.ToString())})");
            }
        }

        return followed;
    }
}
