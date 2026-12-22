using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using IsleBar.Cli;
using IsleBar.Core.Configuration;
using IsleBar.Core.Island;
using IsleBar.Core.Launch;
using IsleBar.Core.SystemWatch;
using IsleBar.Core.Ui;
using Xunit;
using ActivityKind = IsleBar.Core.Island.ActivityKind;

namespace IsleBar.Core.Tests;

/// <summary>Regressions found in the review of 2026-12-23.</summary>
public sealed class Review1223Tests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // ---- the media session's own record (crash ISLEBAR-B) ----

    [Fact]
    public void Position_runs_on_while_playing_and_stands_still_when_paused()
    {
        var at = new MediaPosition(TimeSpan.Zero, TimeSpan.FromSeconds(200), TimeSpan.FromSeconds(50), Now);
        Assert.Equal((200000L, 60000L), at.At(Now.AddSeconds(10), playing: true));
        Assert.Equal((200000L, 50000L), at.At(Now.AddSeconds(10), playing: false));
        Assert.Equal((200000L, 200000L), at.At(Now.AddHours(1), playing: true));   // never past the end
    }

    [Fact]
    public void A_song_without_a_length_has_no_position()
        => Assert.Null(new MediaPosition(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromSeconds(5), Now).At(Now, playing: true));

    [Fact]
    public void What_an_event_said_wins_over_what_was_read_or_carried_over()
    {
        var older = new MediaPosition(TimeSpan.Zero, TimeSpan.FromSeconds(100), TimeSpan.Zero, Now);
        var newer = older with { Position = TimeSpan.FromSeconds(7) };
        var report = new MediaReport();
        Assert.False(report.Known);
        report.SetPlaying(true);
        report.SetPosition(newer);
        report.Offer(false, older);
        Assert.True(report.Known);
        Assert.True(report.Playing);
        Assert.Equal(newer, report.Position);

        var empty = new MediaReport();
        empty.Offer(report);
        Assert.True(empty.Playing);
        Assert.Equal(newer, empty.Position);
    }

    [Fact]
    public void Pausing_and_resuming_keep_the_place_until_the_player_reports_it()
    {
        var report = new MediaReport();
        report.SetPlaying(true, Now);
        report.SetPosition(new MediaPosition(TimeSpan.Zero, TimeSpan.FromMinutes(3), TimeSpan.FromSeconds(10), Now));
        report.SetPlaying(false, Now.AddSeconds(40));
        Assert.Equal(50_000, report.Position!.At(Now.AddSeconds(41), report.Playing)!.Value.Done);   // not back at 10 s
        report.SetPlaying(true, Now.AddSeconds(100));
        Assert.Equal(51_000, report.Position!.At(Now.AddSeconds(101), report.Playing)!.Value.Done);   // not ahead by the pause
        report.SetPosition(new MediaPosition(TimeSpan.Zero, TimeSpan.FromMinutes(3), TimeSpan.FromSeconds(70), Now.AddSeconds(101)));
        Assert.Equal(70_000, report.Position!.At(Now.AddSeconds(101), report.Playing)!.Value.Done);

        // a player that never says when it reported: its own position is the best there is
        report.SetPosition(new MediaPosition(TimeSpan.Zero, TimeSpan.FromMinutes(3), TimeSpan.FromSeconds(20), DateTimeOffset.UnixEpoch));
        report.SetPlaying(false, Now.AddSeconds(200));
        Assert.Equal(20_000, report.Position!.At(Now.AddSeconds(200), report.Playing)!.Value.Done);
    }

    [Fact]
    public void The_playing_music_app_is_picked_and_a_browser_never()
    {
        Assert.Equal(1, MediaSources.Pick([("Spotify.exe", false), ("AppleMusic", true)], "Spotify.exe"));
        Assert.Equal(1, MediaSources.Pick([("AppleMusic", false), ("Spotify.exe", false)], "Spotify.exe"));   // nothing plays: the current one
        Assert.Equal(1, MediaSources.Pick([("chrome", true), ("Spotify.exe", false)], "chrome"));
        Assert.Equal(-1, MediaSources.Pick([("chrome", true), ("msedge", true)], "chrome"));
        Assert.Equal(-1, MediaSources.Pick([], null));
    }

    // ---- "needs an answer" while other agents of the session go on (recorded with Claude Code 2.1.355) ----

    /// <summary>A session whose subagent "a1" asked to run a command; the state file says so since <see cref="AskedAt"/>.</summary>
    private sealed class Asking : IDisposable
    {
        private readonly TempDir _dir = new();
        private readonly string _main;
        public readonly DateTimeOffset AskedAt = DateTimeOffset.UtcNow.AddSeconds(-10);

        public Asking(bool records = true)
        {
            _main = Path.Combine(_dir.Path, "records", "0123abcd-1111.jsonl");
            Directory.CreateDirectory(Subagents);
            if (records)
            {
                Use(null, "toolu_agent", "Agent", AskedAt.AddSeconds(-9));
                Use("a1", "toolu_asked", "Bash", AskedAt.AddSeconds(-6));
            }

            Hook("Notification", "\"notification_type\":\"permission_prompt\",\"message\":\"Claude needs your permission\"");
            File.SetLastWriteTimeUtc(StateFile, AskedAt.UtcDateTime);
        }

        private string Subagents => Path.Combine(_dir.Path, "records", "0123abcd-1111", "subagents");
        private string State => Path.Combine(_dir.Path, "state");
        private string StateFile => Path.Combine(State, "claude_0123abcd.json");
        public ActivityKind? Kind => new ActivityStore(State).ReadById("claude_0123abcd")?.Kind;

        private void Line(string? agent, string line)
            => File.AppendAllText(agent is null ? _main : Path.Combine(Subagents, $"agent-{agent}.jsonl"), line + "\n");

        public void Use(string? agent, string id, string tool, DateTimeOffset at)
            => Line(agent, $$$"""{"type":"assistant","isSidechain":{{{(agent is null ? "false" : "true")}}},"message":{"role":"assistant","content":[{"type":"tool_use","id":"{{{id}}}","name":"{{{tool}}}","input":{}}]},"timestamp":"{{{at:O}}}"}""");

        public void Result(string? agent, string id, DateTimeOffset at, bool refused = false)
            => Line(agent, $$$"""{"type":"user","message":{"role":"user","content":[{"type":"tool_result","content":"x","is_error":{{{(refused ? "true" : "false")}}},"tool_use_id":"{{{id}}}"}]},"timestamp":"{{{at:O}}}"{{{(refused ? ",\"toolDenialKind\":\"user-rejected\"" : "")}}}}""");

        public void Stopped(string agent, DateTimeOffset at)
            => Line(null, $$$"""{"type":"queue-operation","operation":"enqueue","timestamp":"{{{at:O}}}","content":"<task-notification>\n<task-id>{{{agent}}}</task-id>\n<status>killed</status>\n</task-notification>"}""");

        public void Hook(string name, string more = "")
            => CommandRunner.Run(["hook", "--dir", State], new StringWriter(), new StringWriter(), new StringReader(
                $$"""{"hook_event_name":"{{name}}","session_id":"0123abcd-1111","transcript_path":{{JsonSerializer.Serialize(_main)}}{{(more.Length > 0 ? "," + more : "")}}}"""));

        public void Finished(string id, int ms) => Hook("PostToolUse", $"\"tool_name\":\"Read\",\"tool_use_id\":\"{id}\",\"duration_ms\":{ms}");

        public void Dispose() => _dir.Dispose();
    }

    [Fact]
    public void Another_agents_tool_call_leaves_the_question_up()
    {
        using var s = new Asking();
        s.Use("a2", "toolu_read", "Read", s.AskedAt.AddSeconds(3));
        s.Finished("toolu_read", 5);
        Assert.Equal(ActivityKind.AgentPermission, s.Kind);
        s.Finished("toolu_not_written_down_yet", 5);
        Assert.Equal(ActivityKind.AgentPermission, s.Kind);
    }

    [Fact]
    public void A_quick_call_under_way_when_the_question_went_up_is_not_the_answer()
    {
        // a real session (12-23): one agent asked, another was reading files one by one, and the read made 0.6 s before the
        // notification finished 0.7 s after it
        using var s = new Asking();
        s.Use("a2", "toolu_read", "Read", s.AskedAt.AddSeconds(-0.6));
        s.Finished("toolu_read", 5);
        Assert.Equal(ActivityKind.AgentPermission, s.Kind);
    }

    [Fact]
    public void A_call_that_was_already_running_leaves_the_question_up()
    {
        using var s = new Asking();
        s.Use("a2", "toolu_long", "Bash", s.AskedAt.AddSeconds(-8));
        s.Finished("toolu_long", 17000);
        Assert.Equal(ActivityKind.AgentPermission, s.Kind);
    }

    [Fact]
    public void The_answered_call_turns_it_back_into_working()
    {
        using var s = new Asking();
        s.Use("a2", "toolu_long", "Bash", s.AskedAt.AddSeconds(-8));   // another one still runs — that is not a question
        s.Finished("toolu_asked", 900);
        Assert.Equal(ActivityKind.AgentWorking, s.Kind);
    }

    [Fact]
    public void Answering_no_ends_the_question_at_the_agents_next_call()
    {
        using var s = new Asking();
        s.Result("a1", "toolu_asked", s.AskedAt.AddSeconds(4), refused: true);
        s.Use("a1", "toolu_next", "Read", s.AskedAt.AddSeconds(5));
        s.Finished("toolu_next", 5);
        Assert.Equal(ActivityKind.AgentWorking, s.Kind);
    }

    [Fact]
    public void The_conversation_ending_its_turn_is_not_done_while_an_agent_waits()
    {
        using var s = new Asking();
        s.Hook("UserPromptSubmit", "\"prompt\":\"<task-notification>\\n<task-id>a2</task-id>\\n</task-notification>\"");
        Assert.Equal(ActivityKind.AgentPermission, s.Kind);
        s.Hook("Stop");
        Assert.Equal(ActivityKind.AgentPermission, s.Kind);
        s.Result("a1", "toolu_asked", s.AskedAt.AddSeconds(8));
        s.Hook("Stop");
        Assert.Equal(ActivityKind.AgentDone, s.Kind);
    }

    [Fact]
    public void A_stopped_agent_no_longer_asks()
    {
        using var s = new Asking();
        s.Stopped("a1", s.AskedAt.AddSeconds(5));
        s.Hook("Stop");
        Assert.Equal(ActivityKind.AgentDone, s.Kind);
    }

    [Fact]
    public void What_the_person_types_always_starts_working()
    {
        using var s = new Asking();
        s.Hook("UserPromptSubmit", "\"prompt\":\"go on\"");
        Assert.Equal(ActivityKind.AgentWorking, s.Kind);
    }

    [Fact]
    public void Without_records_the_state_changes_as_before()
    {
        using var s = new Asking(records: false);
        s.Finished("toolu_x", 5);
        Assert.Equal(ActivityKind.AgentWorking, s.Kind);
        using var t = new Asking(records: false);
        t.Hook("Stop");
        Assert.Equal(ActivityKind.AgentDone, t.Kind);
    }

    // ---- settings a newer version wrote ----

    [Fact]
    public void Nested_settings_of_a_newer_version_survive_an_older_one()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "islebar.json");
        File.WriteAllText(path, """
            {"values":{"model":"opus","new_option":3},"codex_values":{"new_option":"x"},
             "agent_models":{"antigravity":["a"],"newagent":["m1"],"custom-9":["gone"]},
             "agent_efforts":{"codex":{"m":["low"]},"newagent":{"m":["low"]}},
             "agent_model_names":{"newagent":{"m":"M"}},
             "agent_values":{"antigravity":{"model":"a","new_option":1},"newagent":{"model":"m1"},"custom-9":{"model":"gone"}},
             "custom_agents":[{"id":"custom-1","name":"One","command":"one","new_field":"kept"}]}
            """);
        var store = new ConfigStore(path);
        var settings = store.Load();
        settings.Values.Model = "sonnet";
        Assert.True(store.Save(settings));

        var raw = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.Equal("sonnet", (string)raw["values"]!["model"]!);
        Assert.Equal(3, (int)raw["values"]!["new_option"]!);
        Assert.Equal("x", (string)raw["codex_values"]!["new_option"]!);
        Assert.Equal("m1", (string)raw["agent_models"]!["newagent"]![0]!);
        Assert.Equal("low", (string)raw["agent_efforts"]!["newagent"]!["m"]![0]!);
        Assert.Equal("M", (string)raw["agent_model_names"]!["newagent"]!["m"]!);
        Assert.Equal(1, (int)raw["agent_values"]!["antigravity"]!["new_option"]!);
        Assert.Equal("m1", (string)raw["agent_values"]!["newagent"]!["model"]!);
        Assert.Equal("kept", (string)raw["custom_agents"]![0]!["new_field"]!);
        Assert.Null(raw["agent_models"]!["custom-9"]);   // an added agent that is gone takes its settings with it
        Assert.Null(raw["agent_values"]!["custom-9"]);

        settings.CustomAgents.Clear();
        settings.AgentModels.Clear();
        Assert.True(store.Save(settings));
        raw = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.Empty(raw["custom_agents"]!.AsArray());
        Assert.Null(raw["agent_models"]!["antigravity"]);
    }

    // ---- timers ----

    [Fact]
    public void An_absurd_stopwatch_does_not_throw()
    {
        var watch = TimerParser.ToStopwatch(Now, "sw");
        watch.T0 = -1e300;
        Assert.True(TimerParser.Elapsed(watch, Now) > TimeSpan.Zero);
        watch.Left = double.MaxValue;
        Assert.True(TimerParser.Elapsed(watch, Now) > TimeSpan.Zero);
    }

    [Fact]
    public void A_timer_confirmed_later_still_runs_its_whole_length()
    {
        var timer = TimerParser.ToActivity(TimeSpan.FromMinutes(5), Now);
        var later = TimerParser.StartedLater(timer, TimeSpan.FromSeconds(40));
        Assert.Equal(300, TimerParser.Remaining(later, Now.AddSeconds(40))!.Value.TotalSeconds, 1);
        Assert.Equal(300, TimerParser.Remaining(timer, Now)!.Value.TotalSeconds, 1);   // the original is untouched
        var watch = TimerParser.StartedLater(TimerParser.ToStopwatch(Now, "sw"), TimeSpan.FromSeconds(40));
        Assert.Equal(0, TimerParser.Elapsed(watch, Now.AddSeconds(40))!.Value.TotalSeconds, 1);
    }

    [Fact]
    public void A_copy_can_change_without_the_stores_own_state()
    {
        var timer = TimerParser.ToActivity(TimeSpan.FromMinutes(5), Now);
        Assert.True(TimerParser.Pause(timer.Copy(), Now).IsPaused);
        Assert.False(timer.IsPaused);
    }

    [Fact]
    public void A_half_written_state_file_is_cleaned_up_later()
    {
        using var dir = new TempDir();
        var old = Path.Combine(dir.Path, "claude_x.json.tmp-0123abcd");
        var fresh = Path.Combine(dir.Path, "claude_y.json.tmp-0123abcd");
        File.WriteAllText(old, "");
        File.WriteAllText(fresh, "");
        File.SetLastWriteTimeUtc(old, Now.UtcDateTime.AddHours(-1));
        Assert.Equal(1, new ActivityStore(dir.Path).PruneDead(Now));
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh));   // someone may be writing it right now
    }

    // ---- out of sight, and the taskbar's colour ----

    [Fact]
    public void The_pill_rests_after_a_moment_out_of_sight_and_wakes_at_once()
    {
        var rest = new PillRest();
        Assert.False(rest.Update(true, Now));
        Assert.False(rest.Update(false, Now.AddSeconds(1)));
        Assert.False(rest.Update(false, Now.AddSeconds(2.9)));
        Assert.False(rest.Resting);
        Assert.True(rest.Update(false, Now.AddSeconds(3)));
        Assert.True(rest.Resting);
        Assert.False(rest.Update(false, Now.AddSeconds(60)));
        Assert.True(rest.Update(true, Now.AddSeconds(60.25)));
        Assert.False(rest.Resting);
        Assert.False(rest.Update(false, Now.AddSeconds(61)));   // the wait starts anew
        Assert.False(rest.Resting);
    }

    [Theory]
    [InlineData(0, 0, 1920, 1080, false, true)]       // a full-screen video
    [InlineData(-8, -8, 1928, 1088, false, true)]     // a maximized window over an auto-hidden taskbar
    [InlineData(0, 0, 1920, 1080, true, false)]       // a see-through overlay
    [InlineData(0, 0, 1920, 1032, false, false)]      // a maximized window above the taskbar
    [InlineData(1920, 0, 3840, 1080, false, false)]   // full screen on the other monitor
    public void Only_a_full_screen_window_covers_the_pill(int l, int t, int r, int b, bool seeThrough, bool covers)
        => Assert.Equal(covers, PillRest.Covers(new ScreenRect(l, t, r, b), new ScreenRect(0, 0, 1920, 1080), seeThrough));

    [Fact]
    public void The_band_is_repainted_only_for_a_colour_that_differs_and_stays()
    {
        var beside = new BesideColor();
        (byte, byte, byte) grey = (0xED, 0xEE, 0xEF), near = (0xEC, 0xED, 0xED), blue = (0xD4, 0xE0, 0xF6), almostBlue = (0xD4, 0xE0, 0xF5);
        Assert.Null(beside.Take(near, grey));
        Assert.Null(beside.Take(near, grey));          // as often as it likes
        Assert.Null(beside.Take(blue, grey));          // once: may be a video leaving
        Assert.Null(beside.Take(grey, grey));
        Assert.Null(beside.Take(blue, grey));
        Assert.Equal(almostBlue, beside.Take(almostBlue, grey));
        Assert.Null(beside.Take(blue, null));          // nothing painted yet
        Assert.Null(beside.Take(null, null));          // an unusable read starts over
        Assert.Null(beside.Take(blue, null));
        Assert.Equal(blue, beside.Take(blue, null));
    }

    // ---- others ----

    [Theory]
    [InlineData("{\"trustedWorkspaces\":[],\"trustedWorkspaces\":[]}")]
    [InlineData("{\"last\":\"\\ud83d\"}")]
    public void A_damaged_Antigravity_settings_file_does_not_throw(string json)
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "settings.json");
        File.WriteAllText(path, json);
        FolderTrust.EnsureAntigravity(path, dir.Path);
    }

    [Fact]
    public void Earbuds_that_reconnect_at_once_end_as_connected()
    {
        var tracker = new ConnectionTracker();
        tracker.CompleteEnumeration();
        Assert.True(tracker.Update("c", "Buds", true, Now)!.Value.Connected);
        Assert.Null(tracker.Update("le", "Buds", true, Now.AddSeconds(0.2)));    // its twin
        Assert.False(tracker.Update("c", "Buds", false, Now.AddSeconds(1))!.Value.Connected);
        Assert.Null(tracker.Update("le", "Buds", false, Now.AddSeconds(1.2)));
        Assert.True(tracker.Update("c", "Buds", true, Now.AddSeconds(2))!.Value.Connected);
        Assert.Null(tracker.Update("le", "Buds", true, Now.AddSeconds(2.2)));
    }

    [Theory]
    [InlineData("purge")]
    [InlineData("logs")]
    [InlineData("stop")]
    public void New_Claude_subcommands_are_asked_not_run(string word)
        => Assert.Equal(" " + word, ClaudeArguments.Build("claude", word, new LaunchOptions())[1]);

    [Fact]
    public void New_Codex_subcommands_are_asked_not_run()
        => Assert.Contains(" delete", CodexProfile.Instance.BuildArgs("codex", "delete", new LaunchOptions()));

    // ---- installer/hooks.ps1 ----

    private static string? HooksScript()
    {
        for (var at = new DirectoryInfo(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            if (Path.Combine(at.FullName, "installer", "hooks.ps1") is var path && File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    private static void RunHooks(string home, string exe, params string[] what)
    {
        var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        foreach (var arg in (string[])["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", HooksScript()!, .. what, "-Exe", exe,
                     "-SettingsPath", Path.Combine(home, ".claude", "settings.json"), "-CodexConfig", Path.Combine(home, ".codex", "config.toml"),
                     "-GeminiHome", Path.Combine(home, ".gemini")])
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    [Fact]
    public void Uninstalling_one_version_leaves_the_other_ones_hooks()
    {
        const string store = @"C:\Users\me\AppData\Local\Microsoft\WindowsApps\islebar.exe", setup = @"C:\Users\me\AppData\Local\IsleBar\bin\islebar.exe";
        using var dir = new TempDir();
        foreach (var folder in (string[])[".claude", ".codex", ".gemini"])
        {
            Directory.CreateDirectory(Path.Combine(dir.Path, folder));
        }

        var config = Path.Combine(dir.Path, ".codex", "config.toml");
        var agy = Path.Combine(dir.Path, ".gemini", "config", "hooks.json");
        RunHooks(dir.Path, store, "-Apply");
        File.WriteAllText(config, "notify = [\"" + store.Replace(@"\", @"\\") + "\", \"hook\"]\nmodel = \"x\"\n");

        RunHooks(dir.Path, setup, "-Revert", "-OnlyThisExe");
        Assert.Contains("WindowsApps", File.ReadAllText(agy));
        Assert.Contains("WindowsApps", File.ReadAllText(Path.Combine(dir.Path, ".claude", "settings.json")));
        Assert.Contains("notify", File.ReadAllText(config));

        RunHooks(dir.Path, store, "-Revert", "-OnlyThisExe");
        Assert.False(File.Exists(agy));
        Assert.DoesNotContain("islebar", File.ReadAllText(Path.Combine(dir.Path, ".claude", "settings.json")));
        Assert.DoesNotContain("notify", File.ReadAllText(config));
        Assert.Contains("model", File.ReadAllText(config));
    }
}
