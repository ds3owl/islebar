using IsleBar.Core.Configuration;
using IsleBar.Core.History;
using IsleBar.Core.Localization;
using Xunit;

namespace IsleBar.Core.Tests;

public sealed class HistoryTests
{
    // ---------------- List ----------------

    [Fact]
    public void New_question_goes_last()
        => Assert.Equal(["first", "second"], QuestionHistory.Add(["first"], "second"));

    [Fact]
    public void Repeating_a_question_moves_it_to_the_end()
        => Assert.Equal(
            ["second", "third", "first"],
            QuestionHistory.Add(["first", "second", "third"], "first"));

    [Fact]
    public void Duplicates_do_not_accumulate()
    {
        var history = new List<string>();
        for (var i = 0; i < 10; i++)
        {
            history = QuestionHistory.Add(history, "same question");
        }

        Assert.Equal(["same question"], history);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Empty_question_is_not_added(string? question)
        => Assert.Equal(["first"], QuestionHistory.Add(["first"], question));

    [Fact]
    public void Remembers_at_most_fifty()
    {
        var history = new List<string>();
        for (var i = 0; i < 60; i++)
        {
            history = QuestionHistory.Add(history, $"question {i}");
        }

        Assert.Equal(50, history.Count);
        Assert.Equal("question 10", history[0]);      // the oldest 10 were dropped
        Assert.Equal("question 59", history[^1]);
        Assert.Equal(50, QuestionHistory.Max);
    }

    [Fact]
    public void Does_not_modify_the_original_list()
    {
        var original = new List<string> { "first" };
        QuestionHistory.Add(original, "second");
        Assert.Equal(["first"], original);
    }

    [Fact]
    public void Case_and_whitespace_make_different_questions()
        => Assert.Equal(
            ["hello", "Hello", "hello "],
            QuestionHistory.Add(QuestionHistory.Add(["hello"], "Hello"), "hello "));

    // ---------------- Browsing with Up/Down ----------------

    private static readonly string[] Sample = ["oldest", "middle", "newest"];

    [Fact]
    public void Up_starts_from_most_recent_question()
    {
        var nav = new HistoryNavigator(Sample);
        Assert.Equal("newest", nav.Up(""));
        Assert.Equal("middle", nav.Up("newest"));
        Assert.Equal("oldest", nav.Up("middle"));
    }

    [Fact]
    public void Pressing_up_at_the_top_stays_put()
    {
        var nav = new HistoryNavigator(Sample);
        nav.Up(""); nav.Up(""); nav.Up("");
        Assert.Equal("oldest", nav.Up(""));
        Assert.Equal("oldest", nav.Up(""));
        Assert.Equal(0, nav.Position);
    }

    [Fact]
    public void Draft_is_restored_when_returning_to_the_bottom()
    {
        var nav = new HistoryNavigator(Sample);

        Assert.Equal("newest", nav.Up("half-typed question"));   // pressing Up stashes the draft being typed
        Assert.Equal("middle", nav.Up("newest"));
        Assert.Equal("newest", nav.Down("middle"));
        Assert.Equal("half-typed question", nav.Down("newest"));  // bottom = the draft
        Assert.Equal("half-typed question", nav.Draft);
    }

    [Fact]
    public void Pressing_down_at_the_bottom_keeps_the_draft()
    {
        var nav = new HistoryNavigator(Sample);
        nav.Up("draft");
        nav.Down("newest");
        Assert.Equal("draft", nav.Down("draft"));
        Assert.Equal(Sample.Length, nav.Position);
    }

    [Fact]
    public void Down_first_gives_the_draft_immediately()
    {
        // Down without ever pressing Up → position lands at the bottom and the draft stays as is
        var nav = new HistoryNavigator(Sample);
        Assert.Equal("draft", nav.Down("draft"));
    }

    [Fact]
    public void Typing_forgets_the_position()
    {
        var nav = new HistoryNavigator(Sample);
        nav.Up("draft");
        nav.Up("newest");
        Assert.True(nav.IsBrowsing);

        nav.Reset();                                  // typed a character in the input box
        Assert.False(nav.IsBrowsing);
        Assert.Null(nav.Position);
        Assert.Equal("", nav.Draft);

        Assert.Equal("newest", nav.Up("freshly typed text"));   // starts again from the bottom
        Assert.Equal("freshly typed text", nav.Down("newest"));
    }

    // The input box has one line: it kept only the first line of a question written in the long-question box, so ↑ and Enter sent only
    // that, and every further ↑ gave the same question again (review 12-25).

    [Fact]
    public void A_question_with_line_breaks_is_shown_on_one_line_and_sent_whole()
    {
        const string Whole = "fix this:\n\n    if (a)\r\n        b();";
        var nav = new HistoryNavigator(["older", Whole]);

        var shown = nav.Up("draft");
        Assert.Equal("fix this: if (a) b();", shown);
        nav.BoxChanged(shown);                        // the box reports the text it was given, later and separately
        Assert.Equal(Whole, nav.Question(shown));     // Enter, Shift+Enter
    }

    [Fact]
    public void Up_goes_past_a_question_with_line_breaks_and_down_comes_back_to_the_draft()
    {
        var nav = new HistoryNavigator(["oldest", "a\nb", "c\nd"]);
        var box = "half-typed";
        foreach (var expected in new[] { "c d", "a b", "oldest" })
        {
            box = nav.Up(box);
            nav.BoxChanged(box);
            Assert.Equal(expected, box);
        }

        foreach (var expected in new[] { "a b", "c d", "half-typed" })
        {
            box = nav.Down(box);
            nav.BoxChanged(box);
            Assert.Equal(expected, box);
        }

        Assert.Equal("half-typed", nav.Question(box));
    }

    [Fact]
    public void An_edited_question_is_sent_as_it_stands_in_the_box()
    {
        var nav = new HistoryNavigator(["a\nb"]);
        nav.BoxChanged(nav.Up(""));
        nav.BoxChanged("a b, please");
        Assert.False(nav.IsBrowsing);
        Assert.Equal("a b, please", nav.Question("a b, please"));
        Assert.Equal("a b", nav.Question("a b"));     // typed by hand now
    }

    [Fact]
    public void A_question_brought_back_keeps_its_line_breaks_over_a_mode_switch()
    {
        var nav = new HistoryNavigator(["older", "a\nb"]);
        nav.BoxChanged(nav.Up(""));
        nav.Reset();                                  // Tab to file search and back: the box still holds it
        Assert.Equal("a\nb", nav.Question("a b"));

        Assert.Equal("a b", nav.Up("a b"));           // from the bottom again
        Assert.Equal("a b", nav.Down("a b"));         // it is the draft now
        Assert.Equal("a\nb", nav.Question("a b"));
    }

    [Theory]
    [InlineData("one line", "one line")]
    [InlineData("  spaces stay  ", "  spaces stay  ")]
    [InlineData("a\rb\nc\r\nd", "a b c d")]
    [InlineData("a \n\n\t b\n", "a b")]
    [InlineData("a\vb\fc\u0085d\u2028e\u2029f", "a b c d e f")]
    [InlineData("", "")]
    public void One_line_for_the_input_box(string text, string expected)
        => Assert.Equal(expected, HistoryNavigator.OneLine(text));

    [Theory]
    [InlineData("one line", "one line")]
    [InlineData("a\r\nb\nc\rd", "a\r\nb\nc\rd")]
    [InlineData("Word\vline", "Word\nline")]
    [InlineData("a\vb\fc\u0085d\u2028e\u2029f\v", "a\nb\nc\nd\ne\nf\n")]
    [InlineData("", "")]
    public void Pasted_text_gets_plain_line_breaks(string text, string expected)
        => Assert.Equal(expected, HistoryNavigator.PlainBreaks(text));

    [Fact]
    public void Text_put_back_is_shown_on_one_line_and_sent_with_its_line_breaks()
    {
        var nav = new HistoryNavigator(["older"]);
        var shown = nav.PutBack("first\n    second");
        Assert.Equal("first second", shown);
        nav.BoxChanged(shown);                        // the box reports the text it was given
        Assert.Equal("first\n    second", nav.Question(shown));

        Assert.Equal("older", nav.Up(shown));         // it is the draft for ↑/↓, still whole
        Assert.Equal("first second", nav.Down("older"));
        Assert.Equal("first\n    second", nav.Question("first second"));

        nav.BoxChanged("first second!");
        Assert.Equal("first second!", nav.Question("first second!"));
    }

    // ---------------- Text the arrow menu, the settings or the timer question took the box from ----------------

    private static readonly DateTimeOffset Noon = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly BarMode[] AllModes = [BarMode.Claude, BarMode.Files, BarMode.Web];

    private static TextKeeper Keeping(string text, BarMode mode)
    {
        var keeper = new TextKeeper();
        keeper.Keep(text, mode, Noon);
        return keeper;
    }

    private static KeptText? Back(TextKeeper keeper, BarMode current, DateTimeOffset now, IReadOnlyList<BarMode>? usable = null, string box = "", bool timerAsked = false)
        => keeper.TakeBack(current, usable ?? AllModes, box, timerAsked, now);

    [Fact]
    public void Kept_text_comes_back_once_as_it_was_written()
    {
        var keeper = Keeping("fix this:\n    a();", BarMode.Claude);
        Assert.Equal(new KeptText("fix this:\n    a();", BarMode.Claude, Noon), Back(keeper, BarMode.Claude, Noon.AddMinutes(1)));
        Assert.Null(Back(keeper, BarMode.Claude, Noon.AddMinutes(1)));
    }

    [Theory]
    [InlineData(BarMode.Web)]
    [InlineData(BarMode.Files)]
    public void Kept_text_comes_back_in_its_own_mode_from_the_default_one(BarMode mode)
        => Assert.Equal(mode, Back(Keeping("weather", mode), BarMode.Claude, Noon)?.Mode);

    [Fact]
    public void Kept_text_comes_back_in_its_own_mode_when_the_order_starts_with_another()
        => Assert.Equal(BarMode.Claude, Back(Keeping("question", BarMode.Claude), BarMode.Web, Noon, [BarMode.Web, BarMode.Claude])?.Mode);

    [Fact]
    public void Kept_text_stays_out_of_a_mode_the_person_chose_and_waits()
    {
        var keeper = Keeping("question", BarMode.Claude);
        Assert.Null(Back(keeper, BarMode.Web, Noon.AddMinutes(1)));      // turned the wheel to web search
        Assert.Null(Back(keeper, BarMode.Files, Noon.AddMinutes(2)));
        Assert.Equal("question", Back(keeper, BarMode.Claude, Noon.AddMinutes(3))?.Text);

        keeper = Keeping("question", BarMode.Claude);
        Assert.Null(Back(keeper, BarMode.Web, Noon.AddMinutes(4)));
        Assert.Null(Back(keeper, BarMode.Claude, Noon.AddMinutes(6)));   // waiting doesn't make it younger
    }

    [Fact]
    public void Kept_text_of_a_mode_that_was_turned_off_waits()
    {
        var keeper = Keeping("report", BarMode.Files);
        Assert.Null(Back(keeper, BarMode.Claude, Noon, [BarMode.Claude, BarMode.Web]));
        Assert.Null(Back(keeper, BarMode.Files, Noon, [BarMode.Claude, BarMode.Web]));
        Assert.Equal("report", Back(keeper, BarMode.Claude, Noon)?.Text);
    }

    [Fact]
    public void Kept_text_is_not_put_in_front_of_anything()
    {
        var keeper = Keeping("question", BarMode.Claude);
        Assert.Null(Back(keeper, BarMode.Claude, Noon, box: "C:\\a.txt "));   // a file dropped on the bar
        Assert.Equal("question", Back(keeper, BarMode.Claude, Noon)?.Text);
    }

    [Fact]
    public void Kept_text_leaves_the_box_to_the_timer_question()
    {
        var keeper = Keeping("question", BarMode.Claude);
        Assert.Null(Back(keeper, BarMode.Claude, Noon, timerAsked: true));
        Assert.Equal("question", Back(keeper, BarMode.Claude, Noon)?.Text);
    }

    [Fact]
    public void Kept_text_is_dropped_after_five_minutes()
    {
        Assert.NotNull(Back(Keeping("question", BarMode.Claude), BarMode.Claude, Noon.AddMinutes(5)));

        var keeper = Keeping("question", BarMode.Claude);
        Assert.NotNull(keeper.Current(Noon.AddMinutes(5)));
        Assert.Null(keeper.Current(Noon.AddMinutes(5).AddSeconds(1)));
        Assert.Null(Back(keeper, BarMode.Claude, Noon.AddMinutes(5).AddSeconds(1)));
        Assert.Null(Back(keeper, BarMode.Claude, Noon));   // gone, not only hidden
    }

    [Fact]
    public void A_clock_set_back_a_little_does_not_lose_the_text_and_far_back_does_not_keep_it_for_good()
    {
        Assert.NotNull(Back(Keeping("question", BarMode.Claude), BarMode.Claude, Noon.AddSeconds(-2)));
        Assert.Null(Back(Keeping("question", BarMode.Claude), BarMode.Claude, Noon.AddHours(-1)));
    }

    [Fact]
    public void A_second_text_of_the_same_mode_is_added_to_the_first()
    {
        var keeper = Keeping("first\nhalf ", BarMode.Claude);
        keeper.Keep("second", BarMode.Claude, Noon.AddMinutes(4));
        Assert.Equal(new KeptText("first\nhalf second", BarMode.Claude, Noon.AddMinutes(4)), Back(keeper, BarMode.Claude, Noon.AddMinutes(8)));
    }

    [Fact]
    public void A_text_that_is_too_old_is_not_added_to()
    {
        var keeper = Keeping("old", BarMode.Claude);
        keeper.Keep("new", BarMode.Claude, Noon.AddMinutes(6));
        Assert.Equal("new", Back(keeper, BarMode.Claude, Noon.AddMinutes(6))?.Text);
    }

    [Fact]
    public void A_text_of_another_mode_replaces_the_first()
    {
        var keeper = Keeping("question", BarMode.Claude);
        keeper.Keep("weather", BarMode.Web, Noon);
        Assert.Equal(new KeptText("weather", BarMode.Web, Noon), Back(keeper, BarMode.Web, Noon));
        Assert.Null(Back(keeper, BarMode.Claude, Noon));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void An_empty_box_keeps_what_was_kept_before(string? box)
    {
        var keeper = Keeping("question", BarMode.Claude);
        keeper.Keep(box, BarMode.Web, Noon.AddMinutes(1));
        Assert.Equal(new KeptText("question", BarMode.Claude, Noon), keeper.Current(Noon.AddMinutes(1)));

        keeper = new TextKeeper();
        keeper.Keep(box, BarMode.Claude, Noon);
        Assert.Null(Back(keeper, BarMode.Claude, Noon));
    }

    // ---------------- Typed while the long-question box opens ----------------

    [Theory]
    [InlineData("\n", "", "hello", "\nhello")]                    // Shift+Enter in an empty box, typed on at once
    [InlineData("old draft", "", " more", "old draft more")]
    [InlineData("fix this\n", "fix this", "fix thisand", "fix this\nand")]
    [InlineData("a\nb\n", "a b", "a bc", "a\nb\nc")]              // a question brought back with \u2191 is on one line in the input box
    [InlineData("fix this\n", "fix this", "fix all this", "fix this\n")]   // typed in the middle
    [InlineData("fix this\n", "fix this", "fix this", "fix this\n")]
    [InlineData("\n", "", "", "\n")]
    public void What_is_typed_while_the_long_question_box_opens_is_not_lost(string opening, string shown, string now, string text)
        => Assert.Equal(text, ComposeHandover.TextFor(opening, shown, now));

    // ---------------- Kept over a restart the bar makes by itself (review 12-25) ----------------

    private static readonly UnsentText NothingUnsent = new(null, null);

    [Fact]
    public void An_unsent_question_comes_back_once_after_a_restart()
    {
        using var dir = new TempDir();
        var path = dir.File("unsent.json");
        Assert.True(new UnsentText(null, "첫 줄\n\"second\" line").Save(path, Noon));

        Assert.Equal(new UnsentText(null, "첫 줄\n\"second\" line"), UnsentText.Take(path, Noon.AddSeconds(3)));
        Assert.False(File.Exists(path));
        Assert.Equal(NothingUnsent, UnsentText.Take(path, Noon.AddSeconds(3)));
    }

    [Theory]
    [InlineData(BarMode.Claude)]
    [InlineData(BarMode.Files)]
    [InlineData(BarMode.Web)]
    public void The_input_box_comes_back_with_its_mode_and_apart_from_the_long_question_box(BarMode mode)
    {
        using var dir = new TempDir();
        var path = dir.File("unsent.json");
        var unsent = new UnsentText(new KeptText("two\nlines", mode, Noon.AddMinutes(-3)), "compose");
        Assert.True(unsent.Save(path, Noon));
        Assert.Equal(unsent, UnsentText.Take(path, Noon.AddSeconds(3)));
    }

    [Fact]
    public void A_restart_does_not_make_the_text_younger()
    {
        using var dir = new TempDir();
        var path = dir.File("unsent.json");
        Assert.True(new UnsentText(new KeptText("question", BarMode.Claude, Noon.AddMinutes(-4)), null).Save(path, Noon));

        var keeper = new TextKeeper(UnsentText.Take(path, Noon.AddSeconds(3)).Box);
        Assert.NotNull(keeper.Current(Noon.AddSeconds(3)));
        Assert.Null(Back(keeper, BarMode.Claude, Noon.AddMinutes(2)));
    }

    [Fact]
    public void An_old_file_is_ignored_and_removed()
    {
        using var dir = new TempDir();
        var path = dir.File("unsent.json");
        var unsent = new UnsentText(new KeptText("box", BarMode.Claude, Noon), "compose");
        Assert.True(unsent.Save(path, Noon));
        Assert.Equal(NothingUnsent, UnsentText.Take(path, Noon.AddMinutes(5).AddSeconds(1)));   // the PC was off in between
        Assert.False(File.Exists(path));

        Assert.True(unsent.Save(path, Noon));
        Assert.Equal(unsent, UnsentText.Take(path, Noon.AddMinutes(5)));
    }

    [Theory]
    [InlineData("{\"box\":\"a\",\"mode\":\"claude\",\"compose\":\"b\"}")]
    [InlineData("{\"at\":null,\"compose\":\"b\"}")]
    [InlineData("{\"at\":5,\"compose\":\"b\"}")]
    [InlineData("{\"at\":\"yesterday\",\"compose\":\"b\"}")]
    public void A_file_that_does_not_say_when_it_was_written_is_ignored_and_removed(string content)
    {
        using var dir = new TempDir();
        var path = dir.File("unsent.json");
        File.WriteAllText(path, content);
        Assert.Equal(NothingUnsent, UnsentText.Take(path, Noon));
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData("\"boxAt\":\"2026-12-26T12:00:00+00:00\"")]
    [InlineData("\"mode\":\"images\",\"boxAt\":\"2026-12-26T12:00:00+00:00\"")]
    [InlineData("\"mode\":\"claude\"")]
    public void Box_text_without_its_mode_or_time_is_left_out(string rest)
    {
        using var dir = new TempDir();
        var path = dir.File("unsent.json");
        File.WriteAllText(path, "{\"at\":\"2026-12-26T12:00:00+00:00\",\"compose\":\"b\",\"box\":\"a\"," + rest + "}");
        Assert.Equal(new UnsentText(null, "b"), UnsentText.Take(path, Noon));
    }

    [Fact]
    public void A_file_that_cannot_be_removed_still_gives_its_text_and_stops_counting_later()
    {
        using var dir = new TempDir();
        var path = dir.File("unsent.json");
        Assert.True(new UnsentText(null, "compose").Save(path, Noon));
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))   // another program reads it: no deleting now
        {
            Assert.Equal(new UnsentText(null, "compose"), UnsentText.Take(path, Noon.AddSeconds(3)));
            Assert.True(File.Exists(path));
            Assert.Equal(NothingUnsent, UnsentText.Take(path, Noon.AddHours(1)));
        }
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", " \n")]
    public void Nothing_unsent_leaves_no_file(string? box, string? compose)
    {
        using var dir = new TempDir();
        var path = dir.File("unsent.json");
        var unsent = new UnsentText(box is null ? null : new KeptText(box, BarMode.Claude, Noon), compose);
        Assert.True(unsent.Save(path, Noon));
        Assert.False(File.Exists(path));

        File.WriteAllText(path, "{\"compose\":\"left from before\"}");
        Assert.True(unsent.Save(path, Noon));
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"box\":")]
    [InlineData("[1]")]
    [InlineData("{\"at\":\"2026-12-26T12:00:00+00:00\",\"box\":5,\"compose\":null}")]
    [InlineData("{\"at\":\"2026-12-26T12:00:00+00:00\",\"compose\":\"a\",\"compose\":\"b\"}")]
    public void A_broken_file_is_no_question_and_no_crash(string content)
    {
        using var dir = new TempDir();
        var path = dir.File("unsent.json");
        File.WriteAllText(path, content);
        Assert.Equal(NothingUnsent, UnsentText.Take(path, Noon));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void A_file_that_cannot_be_written_is_reported()
    {
        using var dir = new TempDir();
        Assert.False(new UnsentText(null, "compose").Save(System.IO.Path.Combine(dir.Path, "missing", "unsent.json"), Noon));
    }

    [Fact]
    public void Nothing_happens_without_history()
    {
        var nav = new HistoryNavigator([]);
        Assert.Null(nav.Up("draft"));
        Assert.Null(nav.Down("draft"));
        Assert.Null(nav.Position);
        Assert.False(nav.IsBrowsing);
    }

    [Fact]
    public void Works_without_a_draft()
    {
        var nav = new HistoryNavigator(Sample);
        Assert.Equal("newest", nav.Up(null));
        Assert.Equal("", nav.Down("newest"));
    }

    [Fact]
    public void Launching_records_history_and_saves_to_settings()
    {
        using var dir = new TempDir();
        var store = new ConfigStore(dir.File("islebar.json"));

        Assert.True(store.Update((IsleBarSettings s) =>
        {
            s.History = QuestionHistory.Add(s.History, "build a taskbar search box");
            return true;
        }));
        Assert.True(store.Update((IsleBarSettings s) =>
        {
            s.History = QuestionHistory.Add(s.History, "write tests too");
            return true;
        }));

        Assert.Equal(["build a taskbar search box", "write tests too"], store.Load().History);

        // The saved history can be browsed right away
        var nav = new HistoryNavigator(store.Load().History);
        Assert.Equal("write tests too", nav.Up(""));
    }
}
