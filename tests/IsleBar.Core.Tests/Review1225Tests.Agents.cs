using System.Text.Json;
using IsleBar.Cli;
using IsleBar.Core.Island;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>Regressions found in the review of 2026-12-25: how the pill tells "working", "needs an answer" and "done" apart.</summary>
public sealed class Review1225AgentTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // ---- Codex ----

    private static HookAction Codex(string name, string? agent = null, string command = "a")
        => AgentHook.FromCodexHook($$"""{"hook_event_name":"{{name}}","session_id":"019f2134-0000-7000-8000-000000000001","prompt":"Fix it","tool_name":"Bash","tool_input":{"command":"{{command}}"}{{(agent is null ? "" : $",\"agent_id\":\"{agent}\"")}}}""")!;

    private static ActivityState After(ActivityState? current, HookAction action, int second = 0, CodexAnswer answer = CodexAnswer.Unknown, bool auto = false)
        => CodexAsks.After(action, current, Now.AddSeconds(second), _ => answer, _ => auto)!;

    private static ActivityState CodexWorking()
    {
        var state = After(null, Codex("UserPromptSubmit"));
        state.T0 = Seconds(Now);
        return state;
    }

    private static double Seconds(DateTimeOffset at) => at.ToUnixTimeMilliseconds() / 1000.0;

    [Fact]
    public void An_Esc_still_counts_after_another_agents_command_ended_the_question()
    {
        // the main conversation asks, Esc at second 5, a subagent's command finishes at second 6, the record is looked at after that
        var esc = new TurnEnd(Now.AddSeconds(5));
        var working = After(After(CodexWorking(), Codex("PermissionRequest"), 3), Codex("PostToolUse", "sub"), 6, CodexAnswer.Answered);
        Assert.Equal(ActivityKind.AgentWorking, working.Kind);
        Assert.True(esc.Ends(working));
        Assert.Null(esc.After(working, Now));
        Assert.False(esc.Ends(After(working, Codex("UserPromptSubmit") with { Write = new ActivityState { RawKind = ActivityState.KindAgentWorking, T0 = Seconds(Now.AddSeconds(7)) } })));
    }

    [Fact]
    public void An_Esc_still_counts_after_a_subagent_asked_something()
    {
        var esc = new TurnEnd(Now.AddSeconds(5));
        var asking = After(CodexWorking(), Codex("PermissionRequest", "sub"), 6);
        asking.UpdatedAt = Now.AddSeconds(6);   // the file is written after the Esc
        Assert.True(esc.Ends(asking));
        var kept = CodexAsks.Stopped(asking, _ => CodexAnswer.Unknown)!;
        Assert.Equal(ActivityKind.AgentPermission, kept.Kind);
        Assert.Equal(ActivityKind.AgentDone, After(kept, Codex("PostToolUse", "sub"), 9).Kind);
    }

    [Fact]
    public void An_automatic_question_after_everything_ended_does_not_show_working()
    {
        var ended = After(After(CodexWorking(), Codex("PermissionRequest", "sub"), 1), Codex("Stop"), 2);
        Assert.Equal(ActivityKind.AgentPermission, ended.Kind);
        Assert.Equal(ActivityKind.AgentDone, After(ended, Codex("PermissionRequest", "sub2", "b"), 5, CodexAnswer.Answered, auto: true).Kind);

        var running = After(CodexWorking(), Codex("PermissionRequest", "sub"), 1);
        var working = After(running, Codex("PermissionRequest", "sub2", "b"), 5, CodexAnswer.Answered, auto: true);
        Assert.Equal(ActivityKind.AgentWorking, working.Kind);
        Assert.Single(working.Asks!);
    }

    [Fact]
    public void A_failed_Codex_turn_leaves_a_subagents_question_up_and_shows_after_it()
    {
        var notice = AgentNotices.Stopped("codex", StopReason.Busy, null, Now);
        var asking = After(CodexWorking(), Codex("PermissionRequest", "sub"), 1);
        var kept = CodexAsks.Failed(asking, notice, _ => CodexAnswer.Waiting);
        Assert.Equal(ActivityKind.AgentPermission, kept.Kind);
        var again = After(kept, Codex("PermissionRequest", "sub", "b"), 3, CodexAnswer.Waiting);   // the same subagent asks on
        Assert.Equal(notice.Title, CodexAsks.Review(again, Now, _ => CodexAnswer.Answered)!.Title);
        var shown = After(kept, Codex("PostToolUse", "sub"), 4);
        Assert.Equal((ActivityKind.Notice, ActivityRunState.Error, notice.Title), (shown.Kind, shown.RunState, shown.Title));

        Assert.Same(notice, CodexAsks.Failed(CodexWorking(), notice));
        Assert.Same(notice, CodexAsks.Failed(asking, notice, _ => CodexAnswer.Answered));
    }

    private static bool Alive(ActivityState shown, DateTimeOffset at) => ActivityStore.IsAlive(shown, at, at);

    [Fact]
    public void A_failed_Codex_turn_shows_for_its_full_time_however_late_the_answer_is()
    {
        var asking = After(CodexWorking(), Codex("PermissionRequest", "sub"), 1);
        ActivityState Kept(ActivityState notice) => CodexAsks.Failed(asking, notice, _ => CodexAnswer.Waiting);
        var answered = Now.AddMinutes(40);

        var stopped = Kept(AgentNotices.Stopped("codex", StopReason.Busy, null, Now));
        foreach (var shown in (ActivityState[])[After(stopped, Codex("PostToolUse", "sub"), 40 * 60), CodexAsks.Review(stopped, answered, _ => CodexAnswer.Answered)!])
        {
            Assert.Equal(ActivityKind.Notice, shown.Kind);
            Assert.True(Alive(shown, answered.AddMinutes(29)));
            Assert.False(Alive(shown, answered.AddMinutes(31)));
        }

        var unknown = CodexAsks.Review(Kept(AgentNotices.UsageLimit("codex", null, null, Now.AddHours(-1))), answered, _ => CodexAnswer.Answered)!;
        Assert.True(Alive(unknown, answered.AddMinutes(59)));
        var known = CodexAsks.Review(Kept(AgentNotices.UsageLimit("codex", Now.AddHours(3), null, Now)), answered, _ => CodexAnswer.Answered)!;
        Assert.Equal(Seconds(Now.AddHours(3)), known.Due);   // it resets when it resets
    }

    [Fact]
    public void A_failure_on_the_pill_comes_back_after_a_Codex_subagents_question()
    {
        var notice = AgentNotices.Stopped("codex", StopReason.Busy, null, Now);
        var asking = After(notice, Codex("PermissionRequest", "sub"), 60);
        Assert.Equal(ActivityKind.AgentPermission, asking.Kind);
        var shown = After(asking, Codex("PostToolUse", "sub"), 90);
        Assert.Equal((ActivityKind.Notice, notice.Title), (shown.Kind, shown.Title));

        var late = After(notice, Codex("PermissionRequest", "sub"), 31 * 60);   // that notice was over: it doesn't come back
        Assert.Equal(ActivityKind.AgentDone, After(late, Codex("PostToolUse", "sub"), 32 * 60).Kind);

        var main = After(notice, Codex("PermissionRequest"), 60);   // the main conversation asks: it runs again
        Assert.Equal(ActivityKind.AgentWorking, After(main, Codex("PostToolUse"), 90).Kind);
    }

    // ---- Claude Code ----

    /// <summary>A session whose background agent "a1" asked to run a command ten seconds ago; its records and state file.</summary>
    private sealed class Session : IDisposable
    {
        private readonly TempDir _dir = new();
        private readonly string _id = Guid.NewGuid().ToString("D");
        public readonly DateTimeOffset AskedAt = DateTimeOffset.UtcNow.AddSeconds(-10);

        public Session(string question = "permission_prompt", string tool = "Bash", bool background = true)
        {
            Directory.CreateDirectory(Path.Combine(Records, _id, "subagents"));
            Use(null, "toolu_agent", "Agent", -9);
            if (background)
            {
                Result(null, "toolu_agent", -8.9);
            }

            Use("a1", "toolu_asked", tool, -6);
            Ask(question);
        }

        private string Records => Path.Combine(_dir.Path, "records");
        public string Main => Path.Combine(Records, _id + ".jsonl");
        private string StateId => AgentHook.IdFor("claude", _id);
        public ActivityStore Store => new(Path.Combine(_dir.Path, "state"));
        public ActivityState? State => Store.ReadById(StateId);
        public ActivityKind? Kind => State?.Kind;

        public void Ask(string question)
        {
            Hook("Notification", $"\"notification_type\":\"{question}\",\"message\":\"x\"");
            File.SetLastWriteTimeUtc(State!.SourcePath!, AskedAt.UtcDateTime);
        }

        public void Line(string? agent, string line)
            => File.AppendAllText(agent is null ? Main : Path.Combine(Records, _id, "subagents", $"agent-{agent}.jsonl"), line + "\n");

        public void Use(string? agent, string id, string tool, double second)
            => Line(agent, $$$"""{"type":"assistant","message":{"role":"assistant","content":[{"type":"tool_use","id":"{{{id}}}","name":"{{{tool}}}","input":{}}]},"timestamp":"{{{AskedAt.AddSeconds(second):O}}}"}""");

        public void Result(string? agent, string id, double second, bool refused = false)
            => Line(agent, $$$"""{"type":"user","message":{"role":"user","content":[{"type":"tool_result","content":"x","tool_use_id":"{{{id}}}"}]},"timestamp":"{{{AskedAt.AddSeconds(second):O}}}"{{{(refused ? ",\"toolDenialKind\":\"user-rejected\"" : "")}}}}""");

        /// <summary>The session is told that this agent was stopped.</summary>
        public void Killed(string agent, double second)
            => Line(null, $$$"""{"type":"queue-operation","operation":"enqueue","timestamp":"{{{AskedAt.AddSeconds(second):O}}}","content":"<task-notification>\n<task-id>{{{agent}}}</task-id>\n<status>killed</status>\n</task-notification>"}""");

        /// <summary>As if the turn whose failure waits behind the question had failed that long ago.</summary>
        public void FailedBefore(TimeSpan ago)
        {
            var state = State!;
            (state.Failed!.T0, state.Failed.Due) = (state.Failed.T0 - ago.TotalSeconds, state.Failed.Due - ago.TotalSeconds);
            Store.Write(StateId, state);
        }

        public void Hook(string name, string more = "")
            => CommandRunner.Run(["hook", "--dir", Store.WriteTarget.Directory], new StringWriter(), new StringWriter(), new StringReader(
                $$"""{"hook_event_name":"{{name}}","session_id":"{{_id}}","transcript_path":{{JsonSerializer.Serialize(Main)}}{{(more.Length > 0 ? "," + more : "")}}}"""));

        public void Answered() => Hook("PostToolUse", "\"tool_name\":\"Bash\",\"tool_use_id\":\"toolu_asked\",\"duration_ms\":900");

        public StateLock Lock() => StateLock.Take(StateId);

        public void Dispose() => _dir.Dispose();
    }

    private const string Report = "\"prompt\":\"<task-notification>\\n<task-id>a2</task-id>\\n</task-notification>\"";

    [Fact]
    public void A_failed_Claude_turn_leaves_a_subagents_question_up_and_shows_after_it()
    {
        using var s = new Session();
        s.Hook("StopFailure", "\"error\":\"server_error\"");
        Assert.Equal(ActivityKind.AgentPermission, s.Kind);
        s.Answered();
        Assert.Equal((ActivityKind.Notice, ActivityRunState.Error), (s.Kind!.Value, s.State!.RunState));

        using var next = new Session();   // another turn began before the answer
        next.Hook("StopFailure", "\"error\":\"server_error\"");
        next.Hook("UserPromptSubmit", Report);
        Assert.Equal(ActivityKind.AgentPermission, next.Kind);
        next.Answered();
        Assert.Equal(ActivityKind.AgentWorking, next.Kind);

        using var alone = new Session();   // nobody waits any more
        alone.Result("a1", "toolu_asked", 2);
        alone.Hook("StopFailure", "\"error\":\"server_error\"");
        Assert.Equal(ActivityKind.Notice, alone.Kind);
    }

    [Theory]
    [InlineData("\"error\":\"server_error\"", 40, 30)]
    [InlineData("\"error\":\"rate_limit\"", 90, 60)]   // the reset isn't known: an hour
    public void A_failed_Claude_turn_shows_for_its_full_time_however_late_the_answer_is(string error, int answeredAfter, int minutes)
    {
        using var s = new Session();
        s.Hook("StopFailure", error);
        s.FailedBefore(TimeSpan.FromMinutes(answeredAfter));
        s.Answered();
        var shown = s.State!;
        Assert.Equal(ActivityKind.Notice, shown.Kind);
        Assert.True(Alive(shown, DateTimeOffset.UtcNow.AddMinutes(minutes - 1)));
        Assert.False(Alive(shown, DateTimeOffset.UtcNow.AddMinutes(minutes + 1)));
    }

    [Fact]
    public void A_usage_limit_that_waited_still_ends_when_it_resets()
    {
        using var s = new Session();
        var reset = DateTimeOffset.UtcNow.AddHours(3).ToUnixTimeSeconds();
        s.Hook("StopFailure", $"\"error\":\"rate_limit\",\"rate_limit\":{{\"reset_time\":{reset}}}");
        s.Answered();
        Assert.Equal(ActivityKind.Notice, s.Kind);
        Assert.Equal<double?>(reset, s.State!.Due);
    }

    [Fact]
    public void A_failure_on_the_pill_comes_back_after_a_subagents_question()
    {
        using var s = new Session();
        s.Result("a1", "toolu_asked", 2);
        s.Hook("StopFailure", "\"error\":\"server_error\"");
        var title = s.State!.Title;
        s.Use("a1", "toolu_next", "Bash", -6);
        s.Ask("permission_prompt");
        Assert.Equal(ActivityKind.AgentPermission, s.Kind);
        s.Hook("PostToolUse", "\"tool_name\":\"Bash\",\"tool_use_id\":\"toolu_next\",\"duration_ms\":900");
        Assert.Equal((ActivityKind.Notice, title), (s.Kind!.Value, s.State!.Title));

        var question = new ActivityState { RawKind = ActivityState.KindAgentPermission };
        AgentQuestion.CarryTurn(question, AgentNotices.Stopped("claude", StopReason.Other, null, Now.AddHours(-1)));   // that notice was over
        Assert.Equal(ActivityKind.AgentWorking, AgentQuestion.Answered(question).Kind);
    }

    [Fact]
    public void Stopping_the_agent_that_asked_ends_its_question()
    {
        using var s = new Session();
        s.Hook("UserPromptSubmit", "\"prompt\":\"go on\"");
        s.Ask("permission_prompt");
        s.Killed("a2", 3);   // another one: the question stays
        Assert.Null(AgentQuestion.Review(s.State!, default));
        s.Killed("a1", 4);
        Assert.Equal(ActivityKind.AgentWorking, AgentQuestion.Review(s.State!, default)!.Kind);   // the conversation works on
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Stopping_the_agent_that_asked_clears_the_item_when_the_conversation_had_ended_its_turn(bool askedFirst)
    {
        using var s = new Session();
        s.Hook("UserPromptSubmit", "\"prompt\":\"go on\"");
        if (askedFirst)
        {
            s.Ask("permission_prompt");
            s.Hook("Stop");
        }
        else
        {
            s.Hook("Stop");
            Assert.Equal(ActivityKind.AgentDone, s.Kind);
            s.Ask("permission_prompt");
        }

        var asking = s.State!;
        Assert.Equal(ActivityKind.AgentPermission, asking.Kind);   // the end of the turn doesn't hide the question
        Assert.Equal(s.AskedAt.ToUnixTimeMilliseconds(), asking.AskedAt.ToUnixTimeMilliseconds());
        Assert.Null(AgentQuestion.Review(asking, default));
        s.Killed("a1", 4);
        Assert.Same(AgentQuestion.Gone, AgentQuestion.Review(asking, default));
    }

    [Fact]
    public void Stopping_the_agent_that_asked_clears_the_item_after_the_conversation_was_stopped()
    {
        using var s = new Session();
        s.Hook("UserPromptSubmit", "\"prompt\":\"go on\"");
        s.Ask("permission_prompt");
        var kept = AgentQuestion.Stopped(s.State!, s.AskedAt.AddSeconds(-1), Now)!;
        Assert.Null(AgentQuestion.Review(kept, default));
        s.Killed("a1", 4);
        Assert.Same(AgentQuestion.Gone, AgentQuestion.Review(kept, default));
    }

    [Fact]
    public void A_question_after_the_item_was_cleared_by_a_stop_is_shown_until_its_agent_is_stopped()
    {
        using var s = new Session();   // no item was there when it asked, as after Esc
        var asking = s.State!;
        Assert.False(new TurnEnd(s.AskedAt.AddSeconds(-1)).Ends(asking));   // that stop has nothing to do with it any more
        Assert.Null(AgentQuestion.Review(asking, default));
        Assert.Equal(ActivityKind.AgentWorking, AgentQuestion.Answered(asking).Kind);
        s.Killed("a1", 4);
        Assert.Same(AgentQuestion.Gone, AgentQuestion.Review(asking, default));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-3)]   // too short before the question to be what was asked about
    public void Stopping_the_agent_that_asked_leaves_a_conversation_at_work_when_its_item_was_missing(double second)
    {
        // the person had closed the item, or the hooks were connected in the middle of the turn
        using var s = new Session();
        s.Use(null, "toolu_main", "Bash", second);
        Assert.True(s.State!.Idle);
        s.Killed("a1", 4);
        Assert.Equal(ActivityKind.AgentWorking, AgentQuestion.Review(s.State!, default)!.Kind);

        s.Result(null, "toolu_main", 5);   // nothing shows that it works
        Assert.Same(AgentQuestion.Gone, AgentQuestion.Review(s.State!, default));
    }

    [Fact]
    public void A_call_that_a_stop_cut_off_is_no_work()
    {
        using var s = new Session();
        var kept = AgentQuestion.Stopped(s.State!, s.AskedAt.AddSeconds(-1), Now)!;
        s.Use(null, "toolu_cut", "Bash", -3);
        s.Killed("a1", 4);
        Assert.Same(AgentQuestion.Gone, AgentQuestion.Review(kept, default));
    }

    [Fact]
    public void A_typed_prompt_begins_a_turn_for_the_next_question_too()
    {
        using var s = new Session();
        Assert.True(s.State!.Idle);
        s.Hook("UserPromptSubmit", "\"prompt\":\"go on\"");
        Assert.Equal((ActivityKind.AgentWorking, (bool?)null), (s.Kind!.Value, s.State!.Idle));
        s.Ask("permission_prompt");
        Assert.Null(s.State!.Idle);
        s.Killed("a1", 4);
        Assert.Equal(ActivityKind.AgentWorking, AgentQuestion.Review(s.State!, default)!.Kind);
    }

    [Fact]
    public void The_conversations_own_question_after_its_end_is_answered_with_working()
    {
        using var s = new Session();
        s.Result("a1", "toolu_asked", 2);
        s.Answered();
        s.Use(null, "toolu_main", "Bash", -7);   // a Stop hook of the person's own made Claude go on
        s.Ask("permission_prompt");
        var asking = s.State!;
        Assert.True(asking.Idle);
        s.Hook("PostToolUse", "\"tool_name\":\"Bash\",\"tool_use_id\":\"toolu_main\",\"duration_ms\":900");
        Assert.Equal(ActivityKind.AgentWorking, s.Kind);

        s.Result(null, "toolu_main", 4, refused: true);   // or with "no" and a word, which only the record tells
        Assert.Equal(ActivityKind.AgentWorking, AgentQuestion.Review(asking, default)!.Kind);
    }

    [Fact]
    public void A_Codex_item_never_says_idle()
    {
        using var dir = new TempDir();
        foreach (var name in (string[])["PermissionRequest", "Stop", "PermissionRequest", "PostToolUse", "UserPromptSubmit", "PermissionRequest", "Stop"])
        {
            CommandRunner.Run(["hook", "--agent", "codex", "--dir", dir.Path], new StringWriter(), new StringWriter(), new StringReader(
                $$$"""{"hook_event_name":"{{{name}}}","session_id":"019f2134-0000-7000-8000-000000000001","prompt":"Fix it","tool_name":"Bash","tool_input":{"command":"a"}}"""));
            Assert.DoesNotContain("\"idle\"", File.ReadAllText(Assert.Single(Directory.GetFiles(dir.Path, "*.json"))), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Stopping_the_agent_that_asked_shows_the_failure_that_waited()
    {
        using var s = new Session();
        s.Hook("StopFailure", "\"error\":\"server_error\"");
        s.Killed("a1", 4);
        var shown = AgentQuestion.Review(s.State!, default)!;
        Assert.Equal((ActivityKind.Notice, ActivityRunState.Error), (shown.Kind, shown.RunState));
    }

    [Fact]
    public void A_turn_that_began_while_an_agent_asks_works_on_when_that_agent_is_stopped()
    {
        using var s = new Session();
        s.Hook("UserPromptSubmit", Report);
        Assert.Equal(ActivityKind.AgentPermission, s.Kind);
        s.Killed("a1", 4);
        Assert.Equal(ActivityKind.AgentWorking, AgentQuestion.Review(s.State!, default)!.Kind);
    }

    [Fact]
    public void The_next_question_of_an_agent_in_the_background_still_knows_that_nothing_else_runs()
    {
        using var s = new Session();
        s.Result("a1", "toolu_asked", 2);
        s.Answered();
        Assert.Equal(ActivityKind.AgentWorking, s.Kind);
        s.Use("a1", "toolu_next", "Bash", -5.5);
        s.Ask("permission_prompt");
        Assert.Null(AgentQuestion.Review(s.State!, default));
        s.Killed("a1", 4);
        Assert.Same(AgentQuestion.Gone, AgentQuestion.Review(s.State!, default));
    }

    [Fact]
    public void An_agent_that_was_refused_works_on_when_another_one_ended()
    {
        using var s = new Session();
        s.Use("a3", "toolu_other", "Bash", -7);
        s.Result("a3", "toolu_other", 3);
        s.Killed("a3", 4);
        s.Result("a1", "toolu_asked", 5, refused: true);
        Assert.Equal(ActivityKind.AgentWorking, AgentQuestion.Review(s.State!, default)!.Kind);
    }

    [Fact]
    public void A_turn_that_goes_on_after_its_end_can_still_ask()
    {
        // a Stop hook of the person's own made Claude go on: no event says so
        using var s = new Session();
        s.Hook("Stop");
        s.Use(null, "toolu_main", "Bash", -7);
        s.Ask("permission_prompt");
        s.Killed("a1", 4);
        Assert.Null(AgentQuestion.Review(s.State!, default));
    }

    [Fact]
    public void Stopping_the_conversation_keeps_a_question_that_a_failure_waits_behind()
    {
        using var s = new Session();
        s.Hook("StopFailure", "\"error\":\"server_error\"");
        var failed = s.State!.Failed!.Title;
        var kept = AgentQuestion.Stopped(s.State!, s.AskedAt.AddSeconds(5), Now)!;   // also a stop that came after the question
        Assert.Equal((ActivityKind.AgentPermission, failed), (kept.Kind, kept.Failed?.Title));
        Assert.Equal((ActivityKind.Notice, failed), (AgentQuestion.Answered(kept).Kind, AgentQuestion.Answered(kept).Title));
    }

    [Fact]
    public void Refusing_the_first_of_two_questions_ends_both()
    {
        // Known limit, not what one would want: Esc on the conversation's own question refuses it and stops the turn, and the question of
        // the agent in the background, queued behind it, is open now. In the records its call looks like one that was allowed and still
        // runs, and keeping such a call left "needs you" on for as long as it ran.
        using var s = new Session();
        s.Use(null, "toolu_main", "Bash", -7);
        s.Result(null, "toolu_main", 5, refused: true);
        Assert.Null(AgentQuestion.Stopped(s.State!, s.AskedAt.AddSeconds(5), Now));
    }

    [Fact]
    public void Stopping_the_conversation_ends_a_question_that_was_up_and_leaves_one_that_came_after()
    {
        using var s = new Session();

        // Up before the stop: in a terminal Esc would have answered it, so its command was allowed and still runs. Nothing to answer.
        var later = s.AskedAt.AddSeconds(5);
        Assert.Null(AgentQuestion.Stopped(s.State!, later, Now));
        Assert.True(new TurnEnd(later).Ends(s.State!));
        Assert.Null(new TurnEnd(later).After(s.State!, Now));

        // Asked after the stop by an agent in the background, which runs on.
        var earlier = s.AskedAt.AddSeconds(-1);
        var kept = AgentQuestion.Stopped(s.State!, earlier, Now)!;
        Assert.Equal(ActivityKind.AgentPermission, kept.Kind);
        Assert.Equal(s.AskedAt.ToUnixTimeMilliseconds(), kept.AskedAt.ToUnixTimeMilliseconds());
        var before = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        var answered = AgentQuestion.Answered(kept);
        Assert.Equal(ActivityKind.AgentWorking, answered.Kind);   // never "done": the agent that asked works on
        Assert.True(answered.T0 >= before);                       // and not since the start of the turn that was stopped
        Assert.Null(answered.Ended);

        Assert.Null(AgentQuestion.Review(kept, default));   // still open
        s.Result("a1", "toolu_asked", 5);
        Assert.Equal(ActivityKind.AgentWorking, AgentQuestion.Review(kept, default)!.Kind);

        using var foreground = new Session(background: false);   // it stops with the conversation that waited for it
        Assert.Null(AgentQuestion.Stopped(foreground.State!, foreground.AskedAt.AddSeconds(-1), Now));
    }

    [Fact]
    public void The_start_of_the_turn_outlives_a_question()
    {
        using var s = new Session();
        s.Hook("UserPromptSubmit", "\"prompt\":\"go on\"");
        var start = s.State!.T0;
        s.Ask("permission_prompt");
        Assert.Equal(start, s.State!.T0);
        s.Answered();
        Assert.Equal((ActivityKind.AgentWorking, start), (s.Kind!.Value, s.State!.T0));
    }

    [Fact]
    public void Refusing_with_a_word_ends_the_question_without_a_hook()
    {
        using var s = new Session();
        Assert.Null(AgentQuestion.Review(s.State!, default));
        s.Result("a1", "toolu_asked", 4, refused: true);
        Assert.Equal(ActivityKind.AgentWorking, AgentQuestion.Review(s.State!, default)!.Kind);
        Assert.Null(AgentQuestion.Review(s.State!, DateTimeOffset.UtcNow.AddMinutes(1)));   // seen before

        using var two = new Session();   // another call may be the next question
        two.Use(null, "toolu_other", "Bash", -7);
        two.Result("a1", "toolu_asked", 4, refused: true);
        Assert.Null(AgentQuestion.Review(two.State!, default));
    }

    [Theory]
    [InlineData("elicitation_dialog", "elicitation_response")]
    [InlineData("elicitation_url_dialog", "elicitation_complete")]
    public void Answering_an_MCP_server_ends_its_question_only(string question, string answer)
    {
        using var s = new Session(question, "mcp__tracker__create");
        s.Hook("Notification", $"\"notification_type\":\"{answer}\",\"message\":\"x\"");
        Assert.Equal(ActivityKind.AgentWorking, s.Kind);
        s.Hook("Stop");
        s.Hook("Notification", $"\"notification_type\":\"{answer}\",\"message\":\"x\"");
        Assert.Equal(ActivityKind.AgentDone, s.Kind);

        using var permission = new Session();
        permission.Hook("Notification", $"\"notification_type\":\"{answer}\",\"message\":\"x\"");
        Assert.Equal(ActivityKind.AgentPermission, permission.Kind);
        permission.Ask(question);   // both are open now
        permission.Hook("Notification", $"\"notification_type\":\"{answer}\",\"message\":\"x\"");
        Assert.Equal(ActivityKind.AgentPermission, permission.Kind);
    }

    [Fact]
    public void A_stop_is_kept_until_another_turn_begins()
    {
        static string Line(int second, string text) => $$$"""{"type":"user","message":{"role":"user","content":"{{{text}}}"},"timestamp":"{{{Now.AddSeconds(second):O}}}"}""";
        const string Esc = "[Request interrupted by user]";
        var stop = AgentRecord.ClaudeStop([Line(3, "do it"), Line(5, Esc)], Now, null);
        Assert.NotNull(stop);
        Assert.Equal(stop, AgentRecord.ClaudeStop(["""{"type":"assistant"}"""], Now, stop));   // nothing about it in what came later
        Assert.Null(AgentRecord.ClaudeStop([Line(6, "go on")], Now, stop));
        Assert.Null(AgentRecord.ClaudeStop([Line(5, Esc)], Now.AddSeconds(7), null));          // the turn before

        var state = new ActivityState { RawKind = ActivityState.KindAgentWorking, Agent = "claude", UpdatedAt = Now.AddSeconds(9), T0 = Seconds(Now) };
        Assert.True(new TurnEnd(stop.Value).Ends(state));    // written after the Esc, about the same turn
        state.T0 = Seconds(Now.AddSeconds(6));
        Assert.False(new TurnEnd(stop.Value).Ends(state));
    }

    [Fact]
    public void Claudes_hooks_take_turns_too()
    {
        using var s = new Session();
        var hook = new Thread(() => s.Hook("SessionEnd"));
        using (s.Lock())
        {
            hook.Start();
            Assert.False(hook.Join(500));
            Assert.Equal(ActivityKind.AgentPermission, s.Kind);
        }

        Assert.True(hook.Join(20000));
        Assert.Null(s.State);
    }

    // ---- half an emoji (a lone surrogate) in what the agents write ----

    [Fact]
    public void Half_an_emoji_in_a_record_does_not_silence_the_session()
    {
        Assert.Equal("Good", SessionTitle.FromTail("""{"type":"ai-title","aiTitle":"Good"}""" + "\n" + """{"type":"ai-title","aiTitle":"Bad \ud83d"}"""));
        Assert.False(AgentRecord.IsClaudeInterrupt("""{"type":"user","message":{"content":[{"type":"text","text":"[Request interrupted by user] \ud83d"}]}}"""));
        Assert.Equal(StopReason.Other, AgentUsage.CodexFailureFrom("""{"payload":{"type":"task_complete","error":{"codex_error_info":"\ud83d"}}}""")!.Reason);

        using var s = new Session();
        s.Line(null, $$"""{"type":"queue-operation","operation":"enqueue","content":"\ud83d","timestamp":"{{s.AskedAt:O}}"}""");
        s.Answered();
        Assert.Equal(ActivityKind.AgentWorking, s.Kind);
    }

    [Fact]
    public void Half_an_emoji_in_a_hook_does_not_drop_the_event()
    {
        Assert.Equal(ActivityKind.AgentWorking, AgentHook.FromClaude("""{"hook_event_name":"UserPromptSubmit","session_id":"a","prompt":"\ud83d"}""")!.Write!.Kind);
        var asked = Codex("PermissionRequest", command: "echo \\ud83d").Codex!;
        Assert.NotNull(asked.Call);
        Assert.Equal(asked.Call, Codex("PostToolUse", command: "echo \\ud83d").Codex!.Call);
    }
}
