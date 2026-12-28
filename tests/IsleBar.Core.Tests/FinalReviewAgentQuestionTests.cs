using System.Text.Json;
using IsleBar.Cli;
using IsleBar.Core.Island;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>
/// Found in the last review before 0.3.4 (2026-12-26): three ways in which "needs an answer" went out for good while a question was open.
/// Seconds count from the moment the question went up.
/// </summary>
public sealed class FinalReviewAgentQuestionTests
{
    /// <summary>A Claude Code session with its records and its state file.</summary>
    private sealed class Session : IDisposable
    {
        private readonly TempDir _dir = new();
        private readonly string _id = Guid.NewGuid().ToString("D");
        public readonly DateTimeOffset AskedAt;

        public Session(double askedSecondsAgo = 100)
        {
            AskedAt = DateTimeOffset.UtcNow.AddSeconds(-askedSecondsAgo);
            Use(null, "toolu_agent", -5000, "Agent");   // without the session's own record no question counts as open
            Result(null, "toolu_agent", -5000);
        }

        private string Main => Path.Combine(_dir.Path, "records", _id + ".jsonl");
        private ActivityStore Store => new(Path.Combine(_dir.Path, "state"));
        public ActivityState? State => Store.ReadById(AgentHook.IdFor("claude", _id));
        public ActivityKind? Kind => State?.Kind;

        public string Record(string? agent)
        {
            var folder = Path.Combine(_dir.Path, "records", _id, "subagents");
            Directory.CreateDirectory(folder);
            return agent is null ? Main : Path.Combine(folder, $"agent-{agent}.jsonl");
        }

        private void Line(string? agent, double second, string line)
        {
            File.AppendAllText(Record(agent), line + "\n");
            File.SetLastWriteTimeUtc(Record(agent), AskedAt.AddSeconds(second).UtcDateTime);
        }

        public void Use(string? agent, string id, double second, string tool = "Bash")
            => Line(agent, second, $$$"""{"type":"assistant","message":{"role":"assistant","content":[{"type":"tool_use","id":"{{{id}}}","name":"{{{tool}}}","input":{}}]},"timestamp":"{{{AskedAt.AddSeconds(second):O}}}"}""");

        public void Result(string? agent, string id, double second, bool refused = false)
            => Line(agent, second, $$$"""{"type":"user","message":{"role":"user","content":[{"type":"tool_result","content":"x","tool_use_id":"{{{id}}}"}]},"timestamp":"{{{AskedAt.AddSeconds(second):O}}}"{{{(refused ? ",\"toolDenialKind\":\"user-rejected\"" : "")}}}}""");

        /// <summary>The session is told that this agent has ended or was stopped.</summary>
        public void Ended(string agent, double second)
            => Line(null, second, $$$"""{"type":"queue-operation","operation":"enqueue","timestamp":"{{{AskedAt.AddSeconds(second):O}}}","content":"<task-notification>\n<task-id>{{{agent}}}</task-id>\n</task-notification>"}""");

        public void Hook(string name, string more = "")
            => CommandRunner.Run(["hook", "--dir", Store.WriteTarget.Directory], new StringWriter(), new StringWriter(), new StringReader(
                $$"""{"hook_event_name":"{{name}}","session_id":"{{_id}}","transcript_path":{{JsonSerializer.Serialize(Main)}}{{(more.Length > 0 ? "," + more : "")}}}"""));

        public void Asks()
        {
            Hook("Notification", "\"notification_type\":\"permission_prompt\",\"message\":\"x\"");
            File.SetLastWriteTimeUtc(State!.SourcePath!, AskedAt.UtcDateTime);
        }

        /// <summary>The hook of a call that ends now.</summary>
        public void Finished(string id, double seconds) => Hook("PostToolUse", $"\"tool_name\":\"Bash\",\"tool_use_id\":\"{id}\",\"duration_ms\":{(int)(seconds * 1000)}");

        /// <summary>Whether the question is still open when this call ends at that second (null = the turn's end).</summary>
        public bool Open(string? finished, double second, double took = 0.01)
            => AgentQuestion.StillOpen(Main, AskedAt, finished is null ? null : new HookCall(finished, TimeSpan.FromSeconds(took)), AskedAt.AddSeconds(second), mainEnded: finished is null);

        public void Dispose() => _dir.Dispose();
    }

    // ---- a command that only waited for its turn ----

    [Fact]
    public void A_command_that_waited_for_its_turn_is_not_the_answer_to_another_agents_question()
    {
        // one message of the main conversation runs two builds, one after the other; an agent in the background asks during the first
        using var s = new Session(askedSecondsAgo: 102);
        s.Use(null, "toolu_build", -21);
        s.Use(null, "toolu_test", -19);
        s.Use("a1", "toolu_push", -6);
        s.Asks();
        Assert.True(s.Open("toolu_build", 42, took: 60));
        s.Result(null, "toolu_build", 42);
        s.Finished("toolu_test", 59);
        Assert.Equal(ActivityKind.AgentPermission, s.Kind);
        s.Hook("Stop");
        Assert.Equal(ActivityKind.AgentPermission, s.Kind);   // it was a green "done" with the question open

        s.Finished("toolu_push", 3);
        Assert.Equal(ActivityKind.AgentWorking, s.Kind);
    }

    [Fact]
    public void An_allowed_command_ends_its_question_also_behind_others_of_its_message()
    {
        using var s = new Session();
        s.Use("a2", "toolu_long", -30);   // another agent's command runs all the time and looks like a question
        s.Use("a1", "toolu_first", -20);
        s.Use("a1", "toolu_asked", -19);
        s.Result("a1", "toolu_first", -7);
        Assert.False(s.Open("toolu_asked", 9, took: 4));

        // Two pages fetched side by side: the first still loads when the second asks and is allowed.
        using var pages = new Session();
        pages.Use("a2", "toolu_long", -30);
        pages.Use("a1", "toolu_page", -7, "WebFetch");
        pages.Use("a1", "toolu_asked", -7, "WebFetch");
        pages.Result("a1", "toolu_page", 8);
        Assert.False(pages.Open("toolu_asked", 10, took: 5));

        // A page of the same message finished loading while the question was up; the person allows the other one nine seconds later.
        using var late = new Session();
        late.Use("a2", "toolu_long", -30);
        late.Use("a1", "toolu_page", -8, "WebFetch");
        late.Use("a1", "toolu_asked", -7, "WebFetch");
        late.Result("a1", "toolu_page", 1);
        Assert.False(late.Open("toolu_asked", 12, took: 2));

        // Nobody else waits: whatever ran after the question ends it, as before.
        using var alone = new Session();
        alone.Use(null, "toolu_build", -21);
        alone.Use(null, "toolu_test", -19);
        alone.Result(null, "toolu_build", 42);
        Assert.False(alone.Open("toolu_test", 102, took: 59));
    }

    // ---- a question that waited behind another one for longer than ten minutes ----

    /// <summary>Two agents asked a quarter of an hour ago. The first was allowed six seconds before the second one's question went up.</summary>
    private static Session Queued()
    {
        var s = new Session(askedSecondsAgo: 30);
        s.Ended("a0", -2000);
        s.Use("a1", "toolu_first", -906);
        s.Use("a2", "toolu_second", -876);
        s.Asks();
        return s;
    }

    [Fact]
    public void A_question_that_waited_a_quarter_of_an_hour_behind_another_stays_up()
    {
        using var s = Queued();
        Assert.True(s.Open("toolu_first", 14, took: 20));   // the allowed command ends; its result isn't written down yet
        s.Result("a1", "toolu_first", 14);
        s.Use("a1", "toolu_next", 20, "Read");
        s.Finished("toolu_next", 0.01);
        Assert.Equal(ActivityKind.AgentPermission, s.Kind);
        s.Hook("Stop");
        Assert.Equal(ActivityKind.AgentPermission, s.Kind);

        s.Finished("toolu_second", 3);
        Assert.Equal(ActivityKind.AgentWorking, s.Kind);

        using var refused = Queued();   // or the first one was refused
        refused.Result("a1", "toolu_first", -6, refused: true);
        refused.Use("a1", "toolu_next", 20, "Read");
        Assert.True(refused.Open("toolu_next", 21));
    }

    [Fact]
    public void Stopping_the_agent_that_waited_that_long_ends_its_question()
    {
        using var s = Queued();
        s.Result("a1", "toolu_first", 14);
        s.Ended("a3", 15);
        Assert.Null(AgentQuestion.Review(s.State!, default));
        s.Ended("a2", 16);
        Assert.Equal(ActivityKind.AgentWorking, AgentQuestion.Review(s.State!, default)!.Kind);   // the first agent works on
        s.Ended("a1", 17);
        Assert.Same(AgentQuestion.Gone, AgentQuestion.Review(s.State!, default));
    }

    [Fact]
    public void A_command_behind_a_long_build_of_its_message_can_still_ask()
    {
        using var s = new Session();
        s.Use(null, "toolu_build", -700);
        s.Use(null, "toolu_push", -699);
        s.Result(null, "toolu_build", -6);
        s.Use("a2", "toolu_read", 4, "Read");
        Assert.True(s.Open("toolu_read", 5));
        Assert.False(s.Open("toolu_push", 12, took: 3));   // its own end is the answer
    }

    [Fact]
    public void Calls_cut_off_long_ago_are_no_questions()
    {
        // an hour ago two agents were stopped in the middle of a command: their calls never get a result
        using var s = new Session(askedSecondsAgo: 30);
        s.Use(null, "toolu_before", -3700);   // a long run that began before them and ended minutes ago doesn't make them wait again
        s.Use("a8", "toolu_cut1", -3601);
        s.Use("a9", "toolu_cut2", -3600);
        s.Result(null, "toolu_before", -420);
        s.Use(null, "toolu_since", -1800);
        s.Result(null, "toolu_since", -300);
        s.Use("a1", "toolu_asked", -6);
        s.Asks();
        Assert.Null(AgentQuestion.Review(s.State!, default));
        s.Result("a1", "toolu_asked", 4, refused: true);
        Assert.Equal(ActivityKind.AgentWorking, AgentQuestion.Review(s.State!, default)!.Kind);
        Assert.False(s.Open(null, 6));

        using var stopped = new Session(askedSecondsAgo: 30);
        stopped.Use("a8", "toolu_cut1", -3601);
        stopped.Use("a9", "toolu_cut2", -3600);
        stopped.Use("a1", "toolu_asked", -6);
        stopped.Asks();
        stopped.Ended("a1", 4);
        Assert.Same(AgentQuestion.Gone, AgentQuestion.Review(stopped.State!, default));
    }

    [Fact]
    public void A_call_that_waits_is_found_at_the_end_of_a_large_record_nobody_wrote_to_for_long()
    {
        using var s = Queued();
        var record = s.Record("a2");   // the agent whose question waited: its record is a quarter of an hour old and only its end is read
        var call = File.ReadAllText(record);
        var at = File.GetLastWriteTimeUtc(record);
        File.WriteAllText(record, string.Concat(Enumerable.Repeat("{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"text\",\"text\":\""
            + new string('x', 4000) + "\"}]}}\n", 200)) + call);
        File.SetLastWriteTimeUtc(record, at);
        s.Result("a1", "toolu_first", 14);
        Assert.True(s.Open("toolu_none", 20));
    }

    [Fact]
    public void An_old_record_that_cannot_be_read_does_not_end_the_question()
    {
        using var s = new Session();
        s.Use("a9", "toolu_old", -3600);
        s.Result("a9", "toolu_old", -3599);
        s.Use("a1", "toolu_asked", -6);
        using (new FileStream(s.Record("a9"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.True(s.Open(null, 20));
        }
    }

    // ---- very many agents ----

    /// <summary>One agent waits. Forty others have written since the question, forty before it was asked.</summary>
    private static Session Crowd()
    {
        var s = new Session();
        s.Use(null, "toolu_main", -60);
        s.Result(null, "toolu_main", -59);
        s.Use("a1", "toolu_asked", -6);
        for (var i = 1; i <= 40; i++)
        {
            s.Use($"after{i}", $"toolu_after{i}", i, "Task");   // starting an agent never asks: no result is needed here
            s.Use($"before{i}", $"toolu_before{i}", -10 - i, "Task");
        }

        return s;
    }

    [Fact]
    public void The_agent_that_waits_is_found_among_very_many()
    {
        using var s = Crowd();
        Assert.True(s.Open("toolu_after40", 40));
        Assert.True(s.Open(null, 41));
        s.Result("a1", "toolu_asked", 42);
        Assert.False(s.Open("toolu_asked", 42, took: 3));
        Assert.False(s.Open(null, 43));
    }

    [Fact]
    public void No_more_than_twice_thirty_two_records_are_read()
    {
        using var s = Crowd();
        var locked = new List<FileStream>();   // reading one of these would throw, and the question would count as answered
        try
        {
            for (var i = 1; i <= 8; i++)
            {
                locked.Add(Lock(s.Record($"after{i}")));         // the newest 32 are 9 to 40
                locked.Add(Lock(s.Record($"before{32 + i}")));   // a1 and 1 to 31 are the newest before the question
            }

            Assert.True(s.Open("toolu_after40", 40));
            locked.Add(Lock(s.Record("before31")));
            Assert.False(s.Open("toolu_after40", 40));
        }
        finally
        {
            locked.ForEach(l => l.Dispose());
        }

        static FileStream Lock(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.None);
    }
}
