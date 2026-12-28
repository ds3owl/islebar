using IsleBar.Core.Launch;

namespace IsleBar.Core.Island;

/// <summary>A question of Claude Code's that is on the pill: the session's item, and when it was asked (Unix milliseconds).</summary>
public readonly record struct OpenQuestion(string Item, long AskedAt)
{
    /// <summary>The question an item asks right now, or null. It stays the same one when the item is written again meanwhile.</summary>
    public static OpenQuestion? In(string item, ActivityState? state)
        => state is { Agent: AgentKind.Claude, Kind: ActivityKind.AgentPermission } ? new(item, state.AskedAt.ToUnixTimeMilliseconds()) : null;
}

/// <summary>What came out of one look at Claude Code's sessions.</summary>
/// <param name="Answered">Questions that were answered.</param>
/// <param name="GivenUp">Questions the list doesn't know as such. They are left to the hooks and the record.</param>
/// <param name="PausedFor">The list couldn't be read time after time: how long it isn't asked for. Null if there is no such pause.</param>
public sealed record AnswerNews(IReadOnlyList<OpenQuestion> Answered, IReadOnlyList<OpenQuestion> GivenUp, TimeSpan? PausedFor);

/// <summary>
/// Whether an open question of Claude Code's was answered, judged by its own list of sessions (<see cref="ClaudeSessions"/>), and when to
/// look at that list. No hook and no line of the record tells of a permission being given until the allowed command is through, so
/// "needs you" stayed on for as long as a build took.
/// <para>
/// Only a change counts, never one reading: the session must have been seen waiting since the question went up, and then at work twice in
/// a row, because between two questions in a row it can look busy for a moment. Measured in a real session of Claude Code 2.1.358: the
/// list says "waiting" for as long as any permission prompt is open, also one of an agent in the background, whether the main conversation
/// rests or works and also after another prompt was allowed. Once it is allowed, the list says "busy" while the command runs.
/// </para>
/// Times are those of a clock that only runs forward (the PC's uptime). Not safe for several threads at once.
/// </summary>
public sealed class AnswerCheck
{
    /// <summary>Two readings closer together than this are one.</summary>
    private static readonly TimeSpan Apart = TimeSpan.FromSeconds(1.5);

    /// <summary>The person is at the PC if they used it this recently, and may be answering right now.</summary>
    private static readonly TimeSpan AtThePc = TimeSpan.FromSeconds(15);

    /// <summary>The list is a few seconds late: an input this long before a look may be an answer which that look didn't show yet.</summary>
    private static readonly TimeSpan Late = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How often to look while they aren't: the answer can come from their phone. Also for a question whose session says neither that it
    /// waits nor that it works any more: that can go on for hours.
    /// </summary>
    private static readonly TimeSpan Seldom = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The pauses after <see cref="Enough"/> failed looks, each time it comes to that again without a list in between. Short at first: the
    /// command also fails while the build that was just allowed keeps the PC busy.
    /// </summary>
    private static readonly TimeSpan[] Pauses = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10)];

    /// <summary>This many looks without seeing the session wait, or this many failed looks in a row, are enough.</summary>
    private const int Enough = 3;

    private sealed class Question
    {
        public long AskedAt;
        public TimeSpan Since;       // when it was first followed
        public bool Unread;          // its item couldn't be read just now
        public bool Looked;          // at least one look was made for it
        public bool Waited;          // the session was seen waiting since
        public int Misses;           // looks in a row that didn't show it waiting, nor at work after it had waited
        public bool GivenUp;
        public TimeSpan? BusyAt;     // the first of the readings in a row that said "busy"
    }

    private readonly Dictionary<string, Question> _open = new(StringComparer.OrdinalIgnoreCase);
    private TimeSpan _began, _ended;   // the last look
    private TimeSpan? _pausedUntil;
    private int _failed;
    private int _pauses;               // pauses since the list could last be read

    /// <summary>The questions that are open now. One of the same session that was asked later is another one and starts from nothing.</summary>
    /// <param name="unread">
    /// Items that are there but couldn't be read just now (held by another program for a moment). What is known about their questions is
    /// kept, and they are not asked about until they can be read again.
    /// </param>
    public void Follow(IReadOnlyCollection<OpenQuestion> open, IReadOnlyCollection<string> unread, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(unread);
        foreach (var (item, known) in _open.ToList())
        {
            known.Unread = !open.Any(q => string.Equals(q.Item, item, StringComparison.OrdinalIgnoreCase));
            if (known.Unread && !unread.Contains(item, StringComparer.OrdinalIgnoreCase))
            {
                _open.Remove(item);
            }
        }

        foreach (var question in open)
        {
            if (!_open.TryGetValue(question.Item, out var known) || known.AskedAt != question.AskedAt)
            {
                _open[question.Item] = new Question { AskedAt = question.AskedAt, Since = now };
            }
        }
    }

    /// <summary>
    /// Whether to look now. To be asked at every tick of the watcher, which is the fastest pace. One look is about all questions, so the
    /// one that needs it most often sets the pace.
    /// </summary>
    /// <param name="sinceInput">How long ago the person last used the keyboard or the mouse.</param>
    public bool IsDue(TimeSpan now, TimeSpan sinceInput)
    {
        if (now < _pausedUntil)
        {
            return false;
        }

        return _open.Values.Any(q => !q.Looked && !q.Unread)
            || (now - _ended >= Apart && _open.Values.Any(q => !q.GivenUp && !q.Unread && now - _began >= Pace(q, now, sinceInput)));
    }

    /// <summary>
    /// How long after the last look this question needs the next one. Most answers come soon after the question, and each look starts a
    /// program, so the longer it stays open the less often it is asked about.
    /// </summary>
    private TimeSpan Pace(Question question, TimeSpan now, TimeSpan sinceInput)
    {
        if (question.BusyAt is not null)
        {
            return TimeSpan.Zero;   // answered, if the next reading says the same: also when the person has leaned back since
        }

        // Away means no input since shortly before the last look. An input after that may have been the answer: someone who comes
        // back to a question that waited long allows it and leans back, and the look that followed the keypress still said "waiting".
        // The next look then comes as for someone who is there, not a minute later.
        if (question.Misses >= Enough || (sinceInput > AtThePc && sinceInput > now - _began + Late))
        {
            return Seldom;
        }

        var age = now - question.Since;
        return age < TimeSpan.FromMinutes(2) ? TimeSpan.Zero
            : age < TimeSpan.FromMinutes(10) ? TimeSpan.FromSeconds(10)
            : TimeSpan.FromSeconds(30);
    }

    /// <summary>A look begins. Returns the questions it is for: what it says is not about one that comes up meanwhile.</summary>
    public IReadOnlyList<OpenQuestion> Begin(TimeSpan now)
    {
        _began = now;
        var asked = _open.Where(q => !q.Value.GivenUp && !q.Value.Unread).ToList();
        foreach (var (_, question) in asked)
        {
            question.Looked = true;
        }

        return [.. asked.Select(q => new OpenQuestion(q.Key, q.Value.AskedAt))];
    }

    /// <summary>The look is over.</summary>
    /// <param name="asked">What <see cref="Begin"/> returned.</param>
    /// <param name="sessions">The list, or null if it couldn't be read.</param>
    public AnswerNews End(IReadOnlyList<OpenQuestion> asked, IReadOnlyList<ClaudeSession>? sessions, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(asked);
        _ended = now;
        var answered = new List<OpenQuestion>();
        var givenUp = new List<OpenQuestion>();
        foreach (var one in asked)
        {
            if (!_open.TryGetValue(one.Item, out var question) || question.AskedAt != one.AskedAt)
            {
                continue;   // over, or another one by now
            }

            var status = sessions is null ? ClaudeStatus.Unknown : ClaudeSessions.StatusOf(sessions, one.Item);
            if (status == ClaudeStatus.Busy && question.Waited)
            {
                question.Misses = 0;

                // counted from the end of the one reading to the beginning of the other: what a slow one says may be from either
                if (question.BusyAt is not { } since)
                {
                    question.BusyAt = now;
                }
                else if (_began - since >= Apart)
                {
                    answered.Add(one);
                }

                continue;
            }

            question.BusyAt = null;
            question.Waited |= status == ClaudeStatus.Waiting;
            if (sessions is null)
            {
                continue;   // a failed look says nothing about it
            }

            question.Misses = status == ClaudeStatus.Waiting ? 0 : question.Misses + 1;
            if (!question.Waited && question.Misses >= Enough)
            {
                question.GivenUp = true;
                givenUp.Add(one);
            }
        }

        if (sessions is not null)
        {
            (_failed, _pauses) = (0, 0);
            return new AnswerNews(answered, givenUp, null);
        }

        if (++_failed < Enough)
        {
            return new AnswerNews(answered, givenUp, null);
        }

        var pause = Pauses[Math.Min(_pauses++, Pauses.Length - 1)];
        Pause(now, pause);
        return new AnswerNews(answered, givenUp, pause);
    }

    /// <summary>There is nothing to ask (no Claude Code found, or one too old): the look is over, and the next one comes much later.</summary>
    public void Pause(TimeSpan now) => Pause(now, Pauses[^1]);

    private void Pause(TimeSpan now, TimeSpan length)
    {
        _failed = 0;
        (_ended, _pausedUntil) = (now, now + length);
        foreach (var question in _open.Values)
        {
            question.BusyAt = null;
        }
    }
}
