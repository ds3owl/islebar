using IsleBar.App.Interop;
using IsleBar.App.Options;
using IsleBar.Core.Island;
using IsleBar.Core.Launch;

namespace IsleBar.App.SystemWatch;

/// <summary>
/// Asks Claude Code itself (<c>claude agents --json</c>) whether a question on the pill was answered. It reports nothing when a
/// permission is given, so "needs you" stayed on for as long as the allowed command ran. What counts as answered, and when to ask, is
/// decided by <see cref="AnswerCheck"/>. The command runs only while a question is up, hidden, one at a time.
/// </summary>
internal sealed class ClaudeAnswers
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private readonly object _gate = new();   // never held while the command runs
    private readonly AnswerCheck _check = new();
    private bool _asking;
    private string? _unable;     // why there is nothing to ask, as last logged

    // used only by the one look that is under way, or while there is none
    private string? _installed;  // the Claude Code whose version is known
    private bool _hasList;

    /// <summary>
    /// The questions that are open now, at every tick of the watcher. Returns the work to do on a background thread if it is time to
    /// ask, else null.
    /// </summary>
    /// <param name="unread">Items that are there but couldn't be read this time.</param>
    public Action? Look(IReadOnlyCollection<OpenQuestion> open, IReadOnlyCollection<string> unread)
    {
        lock (_gate)
        {
            _check.Follow(open, unread, Now);
            if (_asking)
            {
                return null;
            }

            if (open.Count == 0)
            {
                // The command found can be one that only starts the real one (some package managers put such a one in PATH), and it looks
                // the same after another version was installed. So what is known of the version ends with the last open question.
                _installed = null;
                return null;
            }

            if (!_check.IsDue(Now, LastInput.Ago()))
            {
                return null;
            }

            _asking = true;
            var questions = _check.Begin(Now);
            return () => Ask(questions);
        }
    }

    /// <summary>The PC's uptime: setting the clock doesn't change it.</summary>
    private static TimeSpan Now => TimeSpan.FromMilliseconds(Environment.TickCount64);

    private void Ask(IReadOnlyList<OpenQuestion> questions)
    {
        IReadOnlyList<ClaudeSession>? sessions = null;
        string? unable = null;
        AnswerNews? news = null;
        var tell = false;
        try
        {
            sessions = List(out unable);
        }
        finally
        {
            lock (_gate)
            {
                if (unable is null)
                {
                    news = _check.End(questions, sessions, Now);
                }
                else
                {
                    _check.Pause(Now);
                }

                tell = unable is not null && unable != _unable;
                _unable = unable;
                _asking = false;
            }
        }

        if (tell)
        {
            TaskbarHost.Log($"claude: not asked whether a question was answered: {unable}");
        }

        if (news is null)
        {
            return;
        }

        foreach (var question in news.Answered)
        {
            End(question);
        }

        if (news.GivenUp.Count > 0)
        {
            TaskbarHost.Log("claude: its session list doesn't show the question, not asked about it again");
        }

        if (news.PausedFor is { } pause)
        {
            TaskbarHost.Log($"claude: its session list could not be read three times, not asked for {pause.TotalMinutes:0} min");
        }
    }

    /// <summary>Takes a question off the pill, if the item still asks that one.</summary>
    private static void End(OpenQuestion question)
    {
        var store = new ActivityStore(AppPaths.StateDirectory);
        using (StateLock.Take(question.Item))
        {
            if (store.ReadById(question.Item) is not { } current || OpenQuestion.In(question.Item, current) != question)
            {
                return;
            }

            var next = AgentQuestion.Answered(current);
            store.Write(question.Item, next);
            TaskbarHost.Log($"{current.Agent}: {current.RawKind} -> {next.RawKind} (its session list says it works on)");
        }
    }

    /// <summary>The running sessions. Null if they couldn't be read this time.</summary>
    /// <param name="unable">Set if asking again makes no sense for now: why.</param>
    private IReadOnlyList<ClaudeSession>? List(out string? unable)
    {
        unable = null;

        var path = ClaudeExecutable.Resolve(ClaudeProfile.Instance);   // found the way it is when the bar starts it
        if (AgentModelLists.Startable([path]) is not { } claude)
        {
            unable = "no claude command that can be started";
            return null;
        }

        // An older Claude Code could take "agents" for a prompt, so its version has to be known first. A run that failed, or printed
        // something else, is no answer and is tried again. An answer counts for the program that gave it, not for one installed since.
        if (ClaudeSessions.Installed(claude) is not { } installed)
        {
            return null;
        }

        if (_installed != installed)
        {
            var said = Run([.. claude, .. ClaudeSessions.VersionArgs]);
            if (ClaudeSessions.VersionIn(said) is null)
            {
                return null;
            }

            (_installed, _hasList) = (installed, ClaudeSessions.HasList(said));
        }

        if (!_hasList)
        {
            unable = "its version has no session list";
            return null;
        }

        return ClaudeSessions.Parse(Run([.. claude, .. ClaudeSessions.ListArgs]));
    }

    /// <summary>
    /// One run of Claude Code. If it takes too long only it is ended: had it started Claude Code's background service, ending that too
    /// would end the person's background sessions.
    /// </summary>
    private static string? Run(IReadOnlyList<string> command)
        => AgentModelLists.Run(command, Limit, AgentKind.Claude, endTree: false, outsideSession: true);
}
