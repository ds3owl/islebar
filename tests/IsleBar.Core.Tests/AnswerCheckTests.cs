using IsleBar.Core.Island;
using IsleBar.Core.Launch;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>Whether a question of Claude Code's was answered, told from its own list of sessions.</summary>
public sealed class AnswerCheckTests
{
    private const string Session = "0a1b2c3d-1111-4222-8333-444455556666";
    private const string Other = "9f8e7d6c-1111-4222-8333-444455556666";
    private static readonly string Item = AgentHook.IdFor(AgentKind.Claude, Session);
    private static readonly string OtherItem = AgentHook.IdFor(AgentKind.Claude, Other);

    // ---- the version ----

    [Theory]
    [InlineData("2.1.161 (Claude Code)", false)]
    [InlineData("2.1.162 (Claude Code)", true)]
    [InlineData("2.1.162", true)]
    [InlineData("2.1.358 (Claude Code)\r\n", true)]
    [InlineData("2.2.0", true)]
    [InlineData("3.0.0", true)]
    [InlineData("2.0.999", false)]
    [InlineData("1.9.999", false)]
    [InlineData("2.1", false)]
    [InlineData("2.1.x", false)]
    [InlineData("2.1.99999999999999999999", false)]
    [InlineData("2.1.9 (Claude Code)", false)]                                               // by number, not as text
    [InlineData("2.10.0 (Claude Code)", true)]
    [InlineData("2.1.162-beta.1 (Claude Code)", true)]
    [InlineData("Warning: the settings file is damaged\r\n2.1.358 (Claude Code)\r\n", true)]
    [InlineData("Warning: the settings file is damaged\n2.1.161 (Claude Code)\n", false)]
    [InlineData("2.1.400 is available\n2.1.161 (Claude Code)\n", false)]                      // the notice names the newer one
    [InlineData("error: 2.1.358", false)]
    [InlineData("claude", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_a_Claude_Code_known_to_have_the_list_is_asked(string? printed, bool has)
        => Assert.Equal(has, ClaudeSessions.HasList(printed));

    [Theory]
    [InlineData("error: 2.1.358")]
    [InlineData("Update available\n")]
    [InlineData("")]
    [InlineData(null)]
    public void An_answer_without_a_version_is_none(string? printed)
    {
        // told apart from a version that is too old: asked again soon, and nothing is remembered
        Assert.Null(ClaudeSessions.VersionIn(printed));
        Assert.Equal(new Version(2, 1, 161), ClaudeSessions.VersionIn("2.1.161 (Claude Code)"));
    }

    [Fact]
    public void Another_Claude_Code_in_the_same_place_is_told_from_the_one_before()
    {
        using var dir = new TempDir();
        var program = dir.File("claude.exe");
        var time = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        void Install(string content, DateTime written)
        {
            File.WriteAllText(program, content);
            File.SetLastWriteTimeUtc(program, written);
        }

        Install("new", time);
        var known = ClaudeSessions.Installed([program]);
        Assert.NotNull(known);
        Assert.Equal(known, ClaudeSessions.Installed([program]));

        Install("older", time);
        Assert.NotEqual(known, ClaudeSessions.Installed([program]));   // another length
        Install("old", time.AddDays(-9));
        Assert.NotEqual(known, ClaudeSessions.Installed([program]));   // another time
        Install("new", time);
        Assert.Equal(known, ClaudeSessions.Installed([program]));

        // with node, what counts is the script
        var node = dir.File("node.exe");
        File.WriteAllText(node, "node");
        var script = ClaudeSessions.Installed([node, program]);
        Install("older", time);
        Assert.NotEqual(script, ClaudeSessions.Installed([node, program]));

        File.Delete(program);
        Assert.Null(ClaudeSessions.Installed([program]));              // just being replaced: nothing is known about it
    }

    // ---- the list ----

    private static ClaudeStatus StatusIn(string rows) => ClaudeSessions.StatusOf(ClaudeSessions.Parse(rows)!, Item);

    [Theory]
    [InlineData("\"status\":\"busy\"", ClaudeStatus.Busy)]
    [InlineData("\"status\":\"idle\"", ClaudeStatus.Idle)]
    [InlineData("\"status\":\"waiting\",\"waitingFor\":\"permission prompt\"", ClaudeStatus.Waiting)]
    [InlineData("\"status\":\"waiting\",\"waitingFor\":\"input needed\"", ClaudeStatus.Waiting)]
    [InlineData("\"status\":\"waiting\",\"waitingFor\":\"something new\"", ClaudeStatus.Waiting)]
    [InlineData("\"status\":\"waiting\"", ClaudeStatus.Waiting)]
    [InlineData("\"status\":\"waiting\",\"waitingFor\":\"dialog open\"", ClaudeStatus.Unknown)]   // a menu the person opened
    [InlineData("\"status\":\"thinking\"", ClaudeStatus.Unknown)]
    [InlineData("\"status\":7", ClaudeStatus.Unknown)]
    [InlineData("\"status\":null", ClaudeStatus.Unknown)]
    [InlineData("\"kind\":\"interactive\"", ClaudeStatus.Unknown)]                              // just started: no status yet
    public void A_row_says_what_its_session_does(string keys, ClaudeStatus status)
        => Assert.Equal(status, StatusIn($$"""[{"pid":1234,"cwd":"C:\\work\\app","startedAt":1798300000000,"new":{"a":[1]},"sessionId":"{{Session}}","name":"fix it",{{keys}}}]"""));

    [Fact]
    public void Only_the_sessions_own_rows_count()
    {
        Assert.Equal(ClaudeStatus.Unknown, StatusIn("[]"));
        Assert.Equal(ClaudeStatus.Unknown, StatusIn($$"""[{"sessionId":"{{Other}}","status":"busy"}]"""));
        Assert.Equal(ClaudeStatus.Unknown, StatusIn("""[{"status":"busy"},{"sessionId":"","status":"busy"},{"sessionId":7,"status":"busy"},{"sessionId":"\ud83d","status":"busy"},"busy",null]"""));
        Assert.Equal(ClaudeStatus.Busy, StatusIn($$"""[{"sessionId":"{{Other}}","status":"idle"},{"status":"idle"},{"sessionId":"{{Session}}","status":"busy"}]"""));
    }

    [Fact]
    public void A_conversation_open_twice_is_busy_only_if_both_are()
    {
        static string Rows(string a, string b) => $$"""[{"sessionId":"{{Session}}","status":"{{a}}"},{"sessionId":"{{Session}}","status":"{{b}}"}]""";
        Assert.Equal(ClaudeStatus.Waiting, StatusIn(Rows("busy", "waiting")));
        Assert.Equal(ClaudeStatus.Busy, StatusIn(Rows("busy", "busy")));
        Assert.Equal(ClaudeStatus.Unknown, StatusIn(Rows("busy", "idle")));

        // a menu open in one of the two terminals says nothing about the other
        static string WithMenu(string other) => $$"""[{"sessionId":"{{Session}}","status":"waiting","waitingFor":"dialog open"},{"sessionId":"{{Session}}","status":"{{other}}"}]""";
        Assert.Equal(ClaudeStatus.Waiting, StatusIn(WithMenu("waiting")));
        Assert.Equal(ClaudeStatus.Unknown, StatusIn(WithMenu("busy")));
    }

    [Theory]
    [InlineData("Warning: the settings file is damaged\n", "")]
    [InlineData("Warning: [permissions] is old\r\n\r\n", "\r\n")]
    [InlineData("\u001b[0m\n", "")]
    [InlineData("\u001b[33mWarning\u001b[0m\n\u001b[1;32m", "\u001b[0m\n")]
    [InlineData("  ", "\n")]
    public void A_list_is_read_with_a_warning_or_a_colour_code_before_it(string before, string after)
    {
        Assert.Equal(ClaudeStatus.Busy, StatusIn($$"""{{before}}[{"sessionId":"{{Session}}","status":"busy"}]{{after}}"""));
        Assert.Equal(ClaudeStatus.Busy, StatusIn($"{before}[\n  {{\n    \"sessionId\": \"{Session}\",\n    \"tags\": [\n],\n    \"status\": \"busy\"\n  }}\n]{after}"));
    }

    [Theory]
    [InlineData("""{"sessionId":"0a1b2c3d-1111-4222-8333-444455556666","status":"busy"}""")]
    [InlineData("2 active agents")]
    [InlineData("[{\"sessionId\":\"0a1b")]
    [InlineData("[] and more")]
    [InlineData("[warning] no list\n[]")]       // not taken for a list without the session
    [InlineData("No sessions: []")]
    [InlineData("null")]
    [InlineData("")]
    [InlineData(null)]
    public void What_is_no_list_is_no_reading(string? printed) => Assert.Null(ClaudeSessions.Parse(printed));

    [Fact]
    public void Half_an_emoji_does_not_throw() => Assert.Null(ClaudeSessions.Parse("[\"" + '\ud83d' + "\"]"));

    // ---- the question ----

    /// <summary>A bar with one question up, whose clock moves by the watcher's three seconds a look.</summary>
    private sealed class Watched
    {
        public readonly AnswerCheck Check = new();
        public TimeSpan Now = TimeSpan.FromHours(5);

        public Watched(params OpenQuestion[] open) => Follow(open.Length == 0 ? [new OpenQuestion(Item, 1000)] : open);

        public void Follow(params OpenQuestion[] open) => Check.Follow(open, [], Now);

        /// <summary>A look that finds these sessions (null: it failed), and the time until the next one can begin.</summary>
        public AnswerNews Look(IReadOnlyList<ClaudeSession>? sessions, double took = 0.5, double next = 2.5)
        {
            var asked = Check.Begin(Now);
            Now += TimeSpan.FromSeconds(took);
            var news = Check.End(asked, sessions, Now);
            Now += TimeSpan.FromSeconds(next);
            return news;
        }

        public bool Answers(ClaudeStatus status, double took = 0.5, double next = 2.5) => Look([new(Session, status)], took, next).Answered.Count > 0;

        public bool Due(double sinceInput = 1) => Check.IsDue(Now, TimeSpan.FromSeconds(sinceInput));
    }

    [Fact]
    public void Waiting_then_busy_twice_is_an_answer()
    {
        var bar = new Watched();
        Assert.False(bar.Answers(ClaudeStatus.Waiting));
        Assert.False(bar.Answers(ClaudeStatus.Waiting));
        Assert.False(bar.Answers(ClaudeStatus.Busy));
        Assert.Equal([new OpenQuestion(Item, 1000)], bar.Look([new(Session, ClaudeStatus.Busy)]).Answered);
    }

    [Theory]
    [InlineData(ClaudeStatus.Waiting)]   // the next question came right after the answer to the first
    [InlineData(ClaudeStatus.Idle)]
    [InlineData(ClaudeStatus.Unknown)]
    public void Busy_once_is_no_answer(ClaudeStatus between)
    {
        var bar = new Watched();
        Assert.False(bar.Answers(ClaudeStatus.Waiting));
        Assert.False(bar.Answers(ClaudeStatus.Busy));
        Assert.False(bar.Answers(between));
        Assert.False(bar.Answers(ClaudeStatus.Busy));
        Assert.True(bar.Answers(ClaudeStatus.Busy));
    }

    [Fact]
    public void Idle_after_waiting_is_no_answer_and_is_looked_at_once_a_minute()
    {
        // an agent in the background got its answer while the main conversation rests: this can go on for hours
        var bar = new Watched();
        Assert.False(bar.Answers(ClaudeStatus.Waiting));
        for (var i = 1; i <= 10; i++)
        {
            Assert.True(bar.Due());
            var news = bar.Look([new(Session, ClaudeStatus.Idle)]);   // began 3 s ago
            Assert.Empty(news.Answered);
            Assert.Empty(news.GivenUp);
            if (i >= 3)
            {
                Assert.False(bar.Due());
                bar.Now += TimeSpan.FromSeconds(56);
                Assert.False(bar.Due());
                bar.Now += TimeSpan.FromSeconds(1);
            }
        }

        // it works after all: that is settled at once
        Assert.True(bar.Due());
        Assert.False(bar.Answers(ClaudeStatus.Busy));
        Assert.True(bar.Due());
        Assert.True(bar.Answers(ClaudeStatus.Busy));
    }

    [Fact]
    public void Three_looks_that_say_nothing_have_to_come_in_a_row()
    {
        foreach (var sign in new[] { ClaudeStatus.Waiting, ClaudeStatus.Busy })
        {
            var bar = new Watched();
            bar.Answers(ClaudeStatus.Waiting);
            bar.Answers(ClaudeStatus.Idle);
            bar.Look([]);
            bar.Answers(sign);
            bar.Answers(ClaudeStatus.Unknown);
            bar.Look(null);                      // a failed one says nothing at all
            bar.Answers(ClaudeStatus.Idle);
            Assert.True(bar.Due());
            bar.Answers(ClaudeStatus.Idle);
            Assert.False(bar.Due());
            bar.Now += TimeSpan.FromMinutes(1);
            bar.Answers(ClaudeStatus.Waiting);   // it says so again: back to the pace of the question's age
            Assert.True(bar.Due());
        }
    }

    [Fact]
    public void A_failed_look_or_a_missing_row_between_two_busy_ones_starts_over()
    {
        foreach (var gap in new IReadOnlyList<ClaudeSession>?[] { null, [], [new(Other, ClaudeStatus.Busy)] })
        {
            var bar = new Watched();
            bar.Answers(ClaudeStatus.Waiting);
            Assert.False(bar.Answers(ClaudeStatus.Busy));
            Assert.Empty(bar.Look(gap).Answered);
            Assert.False(bar.Answers(ClaudeStatus.Busy));
            Assert.True(bar.Answers(ClaudeStatus.Busy));
        }
    }

    [Theory]
    [InlineData(ClaudeStatus.Busy)]
    [InlineData(ClaudeStatus.Idle)]
    [InlineData(ClaudeStatus.Unknown)]
    public void A_session_never_seen_waiting_is_given_up_after_three_looks(ClaudeStatus status)
    {
        var bar = new Watched();
        Assert.Empty(bar.Look([new(Session, status)]).GivenUp);
        Assert.Empty(bar.Look([new(Session, status)]).GivenUp);
        var last = bar.Look([new(Session, status)]);
        Assert.Equal([new OpenQuestion(Item, 1000)], last.GivenUp);
        Assert.Empty(last.Answered);
        bar.Now += TimeSpan.FromHours(1);
        bar.Follow(new OpenQuestion(Item, 1000));
        Assert.False(bar.Due());

        bar.Follow(new OpenQuestion(Item, 2000));   // the session's next question is asked about again
        Assert.True(bar.Due());
    }

    [Fact]
    public void A_session_that_is_not_in_the_list_is_given_up_too()
    {
        // one Claude Code doesn't list (its desktop app, another settings folder) would be asked about for hours
        var bar = new Watched();
        bar.Look([]);
        bar.Look([]);
        Assert.Single(bar.Look([]).GivenUp);
        Assert.False(bar.Due());
    }

    [Fact]
    public void A_failed_look_does_not_count_against_the_question()
    {
        var bar = new Watched();
        bar.Look([]);
        bar.Look(null);
        bar.Look(null);
        Assert.Empty(bar.Look([]).GivenUp);
        Assert.False(bar.Answers(ClaudeStatus.Waiting));
        Assert.False(bar.Answers(ClaudeStatus.Busy));
        Assert.True(bar.Answers(ClaudeStatus.Busy));
    }

    [Fact]
    public void A_new_question_of_the_session_starts_from_nothing()
    {
        var bar = new Watched();
        bar.Answers(ClaudeStatus.Waiting);
        bar.Answers(ClaudeStatus.Busy);
        bar.Follow(new OpenQuestion(Item, 2000));
        Assert.True(bar.Due(sinceInput: 600));                 // asked about at once, also while nobody is there
        Assert.False(bar.Answers(ClaudeStatus.Busy));
        Assert.False(bar.Answers(ClaudeStatus.Busy));
        Assert.False(bar.Answers(ClaudeStatus.Waiting));
        Assert.False(bar.Answers(ClaudeStatus.Busy));
        Assert.True(bar.Answers(ClaudeStatus.Busy));
    }

    [Fact]
    public void A_look_says_nothing_about_a_question_that_came_up_meanwhile()
    {
        var bar = new Watched();
        var asked = bar.Check.Begin(bar.Now);
        bar.Follow(new OpenQuestion(Item, 2000), new OpenQuestion(OtherItem, 2000));
        bar.Now += TimeSpan.FromSeconds(1);
        bar.Check.End(asked, [new(Session, ClaudeStatus.Waiting), new(Other, ClaudeStatus.Waiting)], bar.Now);
        bar.Now += TimeSpan.FromSeconds(2);
        for (var i = 0; i < 2; i++)
        {
            Assert.Empty(bar.Look([new(Session, ClaudeStatus.Busy), new(Other, ClaudeStatus.Busy)]).Answered);
        }
    }

    [Fact]
    public void Readings_less_than_a_second_and_a_half_apart_are_one()
    {
        var bar = new Watched();
        bar.Answers(ClaudeStatus.Waiting);
        Assert.False(bar.Answers(ClaudeStatus.Busy, next: 1.4));
        Assert.False(bar.Answers(ClaudeStatus.Busy, took: 0.05, next: 0.05));   // 1.4 s after the first one ended
        Assert.True(bar.Answers(ClaudeStatus.Busy));                            // 1.5 s after it

        bar = new Watched();
        bar.Answers(ClaudeStatus.Waiting);
        Assert.False(bar.Answers(ClaudeStatus.Busy, took: 8, next: 0.5));
        Assert.False(bar.Answers(ClaudeStatus.Busy, took: 8, next: 0.5));       // a slow one's length doesn't count
        Assert.True(bar.Answers(ClaudeStatus.Busy));
    }

    [Fact]
    public void Two_sessions_questions_are_told_apart()
    {
        var bar = new Watched(new OpenQuestion(Item, 1000), new OpenQuestion(OtherItem, 1500));
        bar.Look([new(Session, ClaudeStatus.Waiting), new(Other, ClaudeStatus.Waiting)]);
        bar.Look([new(Session, ClaudeStatus.Busy), new(Other, ClaudeStatus.Waiting)]);
        Assert.Equal([new OpenQuestion(Item, 1000)], bar.Look([new(Session, ClaudeStatus.Busy), new(Other, ClaudeStatus.Waiting)]).Answered);
        bar.Follow(new OpenQuestion(OtherItem, 1500));
        Assert.Empty(bar.Look([new(Other, ClaudeStatus.Busy)]).Answered);
        Assert.Equal([new OpenQuestion(OtherItem, 1500)], bar.Look([new(Other, ClaudeStatus.Busy)]).Answered);
    }

    [Fact]
    public void A_question_whose_item_could_not_be_read_once_is_not_forgotten()
    {
        var bar = new Watched();
        bar.Answers(ClaudeStatus.Waiting);
        bar.Check.Follow([], [Item], bar.Now);     // held by another program at this tick
        Assert.False(bar.Due());                   // not asked about then
        Assert.Empty(bar.Check.Begin(bar.Now));
        bar.Now += TimeSpan.FromSeconds(3);
        bar.Follow(new OpenQuestion(Item, 1000));
        Assert.True(bar.Due());
        Assert.False(bar.Answers(ClaudeStatus.Busy));
        Assert.True(bar.Answers(ClaudeStatus.Busy));

        // read again, it asks another one: what the session did before doesn't count for that
        bar.Check.Follow([], [Item], bar.Now);
        bar.Follow(new OpenQuestion(Item, 2000));
        Assert.False(bar.Answers(ClaudeStatus.Busy));
        Assert.False(bar.Answers(ClaudeStatus.Busy));

        // gone, or no question any more: forgotten, also when another item couldn't be read
        bar = new Watched();
        bar.Answers(ClaudeStatus.Waiting);
        bar.Check.Follow([], [OtherItem], bar.Now);
        bar.Follow(new OpenQuestion(Item, 1000));
        Assert.False(bar.Answers(ClaudeStatus.Busy));
        Assert.False(bar.Answers(ClaudeStatus.Busy));
        bar.Check.Follow([], [Item, OtherItem], bar.Now);
        bar.Check.Follow([], [], bar.Now);
        Assert.False(bar.Due());
    }

    [Fact]
    public void An_open_question_of_an_agent_in_the_background_stays_whatever_the_conversation_does()
    {
        // Claude Code lists the session as waiting all the time; meanwhile the item is written again with what the conversation did
        using var dir = new TempDir();
        var store = new ActivityStore(dir.Path);
        store.Write(Item, new ActivityState { RawKind = ActivityState.KindAgentPermission, Agent = AgentKind.Claude, State = "run" });
        var question = OpenQuestion.In(Item, store.ReadById(Item))!.Value;
        var bar = new Watched(question);
        ActivityState[] events =
        [
            new() { RawKind = ActivityState.KindAgentDone, Agent = AgentKind.Claude },                    // its turn ended
            new() { RawKind = ActivityState.KindAgentWorking, Agent = AgentKind.Claude, T0 = 1000 },      // another agent's report began the next
            AgentNotices.Stopped(AgentKind.Claude, StopReason.Other, null, DateTimeOffset.UtcNow),        // and that one failed
        ];
        for (var i = 0; i < events.Length; i++)
        {
            store.Write(Item, AgentQuestion.Kept(store.ReadById(Item)!, events[i])!);
            File.SetLastWriteTimeUtc(Path.Combine(dir.Path, Item + ".json"), DateTime.UtcNow.AddSeconds(5 * (i + 1)));
            Assert.Equal(question, OpenQuestion.In(Item, store.ReadById(Item)));
            bar.Follow(question);
            var news = bar.Look([new(Session, ClaudeStatus.Waiting)]);
            Assert.Empty(news.Answered);
            Assert.Empty(news.GivenUp);
        }

        Assert.False(bar.Answers(ClaudeStatus.Busy));   // allowed
        Assert.True(bar.Answers(ClaudeStatus.Busy));
    }

    [Fact]
    public void An_answer_that_could_not_be_written_down_is_reported_again()
    {
        var bar = new Watched();
        bar.Answers(ClaudeStatus.Waiting);
        bar.Answers(ClaudeStatus.Busy);
        Assert.True(bar.Answers(ClaudeStatus.Busy));
        bar.Follow(new OpenQuestion(Item, 1000));   // still on the pill
        Assert.True(bar.Answers(ClaudeStatus.Busy));
        bar.Check.Follow([], [], bar.Now);
        Assert.False(bar.Due());
    }

    // ---- when to look ----

    [Fact]
    public void The_pace_for_a_new_question_is_the_watchers_at_the_PC_and_once_a_minute_away_from_it()
    {
        var bar = new Watched();
        Assert.True(bar.Due(sinceInput: 600));     // the first time at once
        bar.Answers(ClaudeStatus.Waiting);         // began 3 s ago
        Assert.True(bar.Due(sinceInput: 15));
        Assert.False(bar.Due(sinceInput: 16));
        bar.Now += TimeSpan.FromSeconds(56);
        Assert.False(bar.Due(sinceInput: 600));
        bar.Now += TimeSpan.FromSeconds(1);
        Assert.True(bar.Due(sinceInput: 600));
        Assert.False(new AnswerCheck().IsDue(bar.Now, TimeSpan.Zero));   // no question, no look
    }

    [Theory]
    [InlineData(119, 3, 1, true)]        // two minutes: at every tick
    [InlineData(120, 3, 1, false)]
    [InlineData(120, 9.9, 1, false)]     // ten minutes: every 10 s
    [InlineData(120, 10, 1, true)]
    [InlineData(599, 10, 1, true)]
    [InlineData(600, 10, 1, false)]
    [InlineData(600, 29.9, 1, false)]    // then every 30 s
    [InlineData(600, 30, 1, true)]
    [InlineData(20000, 30, 1, true)]
    [InlineData(100, 30, 600, false)]    // nobody at the PC: once a minute at any age
    [InlineData(100, 60, 600, true)]
    [InlineData(600, 59.9, 600, false)]
    [InlineData(600, 60, 600, true)]
    [InlineData(900, 30, 31, true)]      // an input just before the last look may be the answer it didn't show yet: the pace of someone there
    [InlineData(900, 29.9, 31, false)]
    [InlineData(900, 30, 36, false)]     // an input well before it was seen by that look
    [InlineData(900, 60, 66, true)]
    public void The_pace_drops_with_the_age_of_the_question(double age, double sinceLook, double sinceInput, bool due)
    {
        var bar = new Watched();
        var asked = bar.Now;
        bar.Now = asked + TimeSpan.FromSeconds(age - sinceLook);
        bar.Answers(ClaudeStatus.Waiting);
        bar.Now = asked + TimeSpan.FromSeconds(age);
        bar.Follow(new OpenQuestion(Item, 1000));   // followed all the time: the age is that since the first
        Assert.Equal(due, bar.Due(sinceInput));
    }

    [Fact]
    public void The_question_that_asks_for_the_fastest_pace_sets_it()
    {
        OpenQuestion old = new(Item, 1000), young = new(OtherItem, 2000);
        var bar = new Watched(old);
        bar.Answers(ClaudeStatus.Waiting);
        bar.Now += TimeSpan.FromMinutes(20);
        bar.Follow(old, young);
        bar.Look([new(Session, ClaudeStatus.Waiting), new(Other, ClaudeStatus.Waiting)]);
        Assert.True(bar.Due());
        bar.Follow(old);
        Assert.False(bar.Due());
        bar.Now += TimeSpan.FromSeconds(27);
        Assert.True(bar.Due());
    }

    [Theory]
    [InlineData(ClaudeStatus.Waiting, 1, 180)]    // 40 in the first 2 minutes, 40 in the next 8, then 2 a minute
    [InlineData(ClaudeStatus.Waiting, 600, 60)]
    [InlineData(ClaudeStatus.Idle, 1, 63)]        // waited, then rests with the question still up
    public void An_open_question_costs_this_many_looks_in_an_hour(ClaudeStatus then, double sinceInput, int looks)
    {
        var bar = new Watched();
        var asked = bar.Now;
        var made = 0;
        for (var at = asked; at < asked + TimeSpan.FromHours(1); at += TimeSpan.FromSeconds(3))
        {
            bar.Now = at;
            if (bar.Due(sinceInput))
            {
                bar.Answers(made++ == 0 ? ClaudeStatus.Waiting : then);
            }
        }

        Assert.Equal(looks, made);
    }

    [Fact]
    public void A_first_busy_is_settled_at_the_next_tick_also_when_nobody_is_at_the_PC_any_more()
    {
        var bar = new Watched();
        bar.Answers(ClaudeStatus.Waiting);
        bar.Now += TimeSpan.FromHours(1);                          // the slowest pace of all
        Assert.False(bar.Answers(ClaudeStatus.Busy, took: 5, next: 1));
        Assert.False(bar.Due(sinceInput: 600));                    // too soon to count
        bar.Now += TimeSpan.FromSeconds(3);
        Assert.True(bar.Due(sinceInput: 600));
        Assert.False(bar.Answers(ClaudeStatus.Waiting));           // no answer: the next question came right after it
        Assert.False(bar.Due(sinceInput: 600));
        bar.Now += TimeSpan.FromMinutes(1);
        Assert.False(bar.Answers(ClaudeStatus.Busy));
        Assert.True(bar.Due(sinceInput: 600));
        Assert.True(bar.Answers(ClaudeStatus.Busy));

        // never seen waiting: it can't be an answer, so there is nothing to settle
        bar = new Watched();
        bar.Answers(ClaudeStatus.Busy);
        Assert.False(bar.Due(sinceInput: 600));
    }

    [Fact]
    public void A_look_that_could_not_count_is_not_made()
    {
        var bar = new Watched();
        bar.Answers(ClaudeStatus.Waiting, took: 2, next: 1);
        Assert.False(bar.Due());
        bar.Now += TimeSpan.FromSeconds(3);
        Assert.True(bar.Due());
    }

    [Fact]
    public void Three_failed_looks_in_a_row_pause_it_for_longer_each_time()
    {
        var bar = new Watched();
        Assert.Null(bar.Look(null).PausedFor);
        Assert.Null(bar.Look(null).PausedFor);
        Assert.Null(bar.Look([new(Session, ClaudeStatus.Waiting)]).PausedFor);
        Assert.Null(bar.Look(null).PausedFor);
        Assert.Null(bar.Look(null).PausedFor);
        Assert.True(bar.Due());
        Assert.Equal(TimeSpan.FromMinutes(1), bar.Look(null, next: 0).PausedFor);
        bar.Follow(new OpenQuestion(Item, 1000), new OpenQuestion(OtherItem, 2000));
        bar.Now += TimeSpan.FromSeconds(59);
        Assert.False(bar.Due());                   // nor for a new question
        bar.Now += TimeSpan.FromSeconds(1);
        Assert.True(bar.Due());

        foreach (var minutes in new[] { 2, 5, 10, 10, 10 })
        {
            Assert.Null(bar.Look(null).PausedFor);       // three more
            Assert.Null(bar.Look(null).PausedFor);
            Assert.Equal(TimeSpan.FromMinutes(minutes), bar.Look(null, next: 0).PausedFor);
            bar.Now += TimeSpan.FromSeconds((minutes * 60) - 1);
            Assert.False(bar.Due());
            bar.Now += TimeSpan.FromSeconds(1);
            Assert.True(bar.Due());
        }

        Assert.Null(bar.Look(null).PausedFor);
        Assert.False(bar.Answers(ClaudeStatus.Busy));    // a list again, and it still knows that the session waited
        Assert.True(bar.Answers(ClaudeStatus.Busy));
        bar.Look(null);
        bar.Look(null);
        Assert.Equal(TimeSpan.FromMinutes(1), bar.Look(null).PausedFor);
    }

    [Fact]
    public void With_nothing_to_ask_it_pauses_at_once()
    {
        var bar = new Watched();
        bar.Check.Begin(bar.Now);
        bar.Check.Pause(bar.Now);
        bar.Now += TimeSpan.FromMinutes(9);
        Assert.False(bar.Due());
        bar.Now += TimeSpan.FromMinutes(1);
        Assert.True(bar.Due());

        // not one of the pauses that grow: those begin with the shortest after it
        bar.Look(null);
        bar.Look(null);
        Assert.Equal(TimeSpan.FromMinutes(1), bar.Look(null).PausedFor);
    }

    // ---- which question an item asks ----

    [Fact]
    public void A_question_stays_the_same_one_when_its_item_is_written_again()
    {
        using var dir = new TempDir();
        var store = new ActivityStore(dir.Path);
        store.Write(Item, new ActivityState { RawKind = ActivityState.KindAgentPermission, Agent = AgentKind.Claude, State = "run" });
        var asking = store.ReadById(Item)!;
        var question = OpenQuestion.In(Item, asking);
        Assert.NotNull(question);

        // the main conversation fails while a subagent's question stays up
        store.Write(Item, AgentQuestion.Kept(asking, AgentNotices.Stopped(AgentKind.Claude, StopReason.Other, null, DateTimeOffset.UtcNow))!);
        File.SetLastWriteTimeUtc(Path.Combine(dir.Path, Item + ".json"), DateTime.UtcNow.AddSeconds(5));
        Assert.Equal(question, OpenQuestion.In(Item, store.ReadById(Item)));

        // another one goes up in its place
        store.Write(Item, new ActivityState { RawKind = ActivityState.KindAgentPermission, Agent = AgentKind.Claude, State = "run" });
        File.SetLastWriteTimeUtc(Path.Combine(dir.Path, Item + ".json"), DateTime.UtcNow.AddSeconds(9));
        Assert.NotEqual(question, OpenQuestion.In(Item, store.ReadById(Item)));

        Assert.Null(OpenQuestion.In(Item, AgentQuestion.Answered(asking)));
        Assert.Null(OpenQuestion.In("codex_1", new ActivityState { RawKind = ActivityState.KindAgentPermission, Agent = AgentKind.Codex }));
        Assert.Null(OpenQuestion.In(Item, null));
    }
}
