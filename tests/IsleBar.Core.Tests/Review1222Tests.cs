using IsleBar.Cli;
using IsleBar.Core.Configuration;
using IsleBar.Core.Island;
using IsleBar.Core.Launch;
using IsleBar.Core.Search;
using IsleBar.Core.SystemWatch;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>Regressions found in the code review of 2026-12-22.</summary>
public sealed class Review1222Tests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static double Sec(DateTimeOffset at) => at.ToUnixTimeMilliseconds() / 1000.0;

    [Fact]
    public void The_status_line_reading_gives_the_usage_limit_its_time()
    {
        using var dir = new TempDir();
        var reset = Now.AddHours(3).ToUnixTimeSeconds();
        var status = "{\"rate_limits\":{\"five_hour\":{\"used_percentage\":99,\"resets_at\":" + reset + "},\"seven_day\":{\"used_percentage\":40,\"resets_at\":" + (reset + 90000) + "}}}";
        CommandRunner.Run(["statusline", "--dir", dir.Path], new StringWriter(), new StringWriter(), new StringReader(status));
        CommandRunner.Run(["hook", "--dir", dir.Path], new StringWriter(), new StringWriter(),
            new StringReader("""{"hook_event_name":"StopFailure","session_id":"abcd1234","error":"rate_limit","last_assistant_message":"API Error: Rate limit reached"}"""));
        var state = new ActivityStore(dir.Path).ReadById("claude_abcd1234")!;
        Assert.Equal(ActivityKind.Notice, state.Kind);
        Assert.Equal(reset, (long)state.Due!.Value);
        Assert.NotNull(state.Msg);
    }

    [Fact]
    public void A_passed_or_damaged_reset_is_not_used()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "r.txt");
        File.WriteAllText(file, Now.AddHours(-1).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Null(AgentUsage.RememberedReset(file, Now));
        File.WriteAllText(file, "x");
        Assert.Null(AgentUsage.RememberedReset(file, Now));
        Assert.Null(AgentUsage.RememberedReset(file + "2", Now));
    }

    [Fact]
    public void Only_timers_wait_for_a_click_after_they_end()
    {
        var hold = ActivityStore.HoldFor(0);
        var notice = new ActivityState { RawKind = ActivityState.KindNotice, State = "run", Due = Sec(Now) };
        Assert.True(ActivityStore.IsAlive(notice, Now, Now.AddSeconds(-1), hold));
        Assert.False(ActivityStore.IsAlive(notice, Now, Now.AddSeconds(5), hold));
        var timer = new ActivityState { RawKind = ActivityState.KindTimer, State = "run", Due = Sec(Now), Total = 60 };
        Assert.True(ActivityStore.IsAlive(timer, Now, Now.AddHours(5), hold));
    }

    [Fact]
    public void A_24_hour_timer_is_still_there_when_it_ends()
    {
        using var dir = new TempDir();
        var store = new ActivityStore(dir.Path);
        var start = Now.AddDays(-1).AddSeconds(-2);
        var path = store.Write("t", TimerParser.ToActivity(TimeSpan.FromDays(1), start, null));
        File.SetLastWriteTimeUtc(path, start.UtcDateTime);
        Assert.Single(store.Read(Now));
        Assert.Equal(0, store.PruneDead(Now));
        Assert.Empty(store.Read(Now.AddMinutes(1)));
    }

    [Fact]
    public void An_end_time_in_milliseconds_does_not_throw()
    {
        var state = new ActivityState { RawKind = ActivityState.KindTimer, State = "run", Due = Now.ToUnixTimeMilliseconds() * 1000.0, Total = 60 };
        Assert.True(TimerParser.Remaining(state, Now) > TimeSpan.Zero);
        Assert.NotNull(IslandSelector.Select([state]).Primary);
    }

    [Fact]
    public void Defaults_read_during_a_lock_never_replace_the_settings()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "islebar.json");
        File.WriteAllText(file, """{"lang":"ko","history":["a"]}""");
        var store = new ConfigStore(file);
        IsleBarSettings settings;
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            settings = store.Load();
        }

        Assert.True(settings.HoldsDefaultsForUnreadableFile);
        Assert.True(store.Save(settings));     // nothing was changed on them: nothing to write
        Assert.NotNull(store.TryLoad());       // reading single values later must not lift the protection
        Assert.True(store.Save(settings));
        Assert.Equal("""{"lang":"ko","history":["a"]}""", File.ReadAllText(file));
        Assert.Equal("ko", store.Load().Lang);
        Assert.False(store.Load().HoldsDefaultsForUnreadableFile);
        Assert.True(settings.HoldsDefaultsForUnreadableFile);
        Assert.True(store.Save(store.Load()));
    }

    [Fact]
    public void Saving_waits_for_a_short_read_by_another_program()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "islebar.json");
        File.WriteAllText(file, """{"lang":"ko"}""");
        var store = new ConfigStore(file);
        var settings = store.Load();
        settings.Lang = "ja";
        var reader = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);   // no delete sharing
        // its own thread: the pool can be busy with other tests, and the read must really end after 150 ms
        var release = new Thread(() => { Thread.Sleep(150); reader.Dispose(); });
        release.Start();
        Assert.True(store.Save(settings));
        release.Join();
        Assert.Equal("ja", store.Load().Lang);
    }

    [Theory]
    [InlineData("{\"projects\":{\"x\":\"\\ud83d\"}}")]
    [InlineData("{\"projects\":{\"c:/a\":{},\"c:/a\":{}}}")]
    public void An_odd_claude_json_never_throws(string json)
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, ".claude.json");
        File.WriteAllText(file, json);
        FolderTrust.Ensure(file, dir.Path);
    }

    [Fact]
    public void A_folder_listed_inline_for_codex_is_not_added_twice()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "config.toml");
        var text = "[projects]\n'" + FolderTrust.CodexKeyFor(dir.Path) + "' = { trust_level = \"untrusted\" }\n";
        File.WriteAllText(file, text);
        Assert.False(FolderTrust.EnsureCodex(file, dir.Path));
        Assert.Equal(text, File.ReadAllText(file));
    }

    [Theory]
    [InlineData("Passwort: Sommer24")]
    [InlineData("mot de passe : Sommer24")]
    [InlineData("contraseña: Sommer24")]
    [InlineData("senha: Sommer24")]
    [InlineData("パスワード：Sommer24")]
    [InlineData("密码：Sommer24")]
    public void Passwords_are_hidden_in_the_other_languages_too(string text) => Assert.True(ClipboardRules.LooksSecret(text));

    [Fact]
    public void Uninstaller_apps_can_be_found_but_uninstall_entries_cannot()
    {
        AppEntry[] apps = [new("Revo Uninstaller", @"C:\p\RevoUnin.exe"), new("Uninstall Foo", @"C:\p\unins000.exe"), new("Bar", @"C:\p\uninstall.exe")];
        Assert.Equal(["Revo Uninstaller"], AppMatch.Find(apps, "revo").Select(a => a.Name));
        Assert.Empty(AppMatch.Find(apps, "foo"));
        Assert.Empty(AppMatch.Find(apps, "bar"));
    }

    [Fact]
    public void One_impossible_event_does_not_silence_the_calendar()
    {
        var tomorrow = Now.AddDays(1).UtcDateTime;
        var ics = $"BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:a\r\nDTSTART:20200101T000000Z\r\nRRULE:FREQ=YEARLY;INTERVAL=99999999\r\nSUMMARY:bad\r\nEND:VEVENT\r\nBEGIN:VEVENT\r\nUID:b\r\nDTSTART:{tomorrow:yyyyMMdd'T'HHmmss'Z'}\r\nSUMMARY:good\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        Assert.Contains(IcsSchedule.Occurrences(IcsParser.Parse(ics), Now, Now.AddDays(3)), o => o.Summary == "good");
    }

    [Theory]
    [InlineData("--total", "12.5")]
    [InlineData("--done", "abc")]
    [InlineData("--due", "tomorrow")]
    public void A_bad_number_is_reported(string option, string value)
    {
        using var dir = new TempDir();
        var error = new StringWriter();
        Assert.NotEqual(0, CommandRunner.Run(["push", "--dir", dir.Path, "--id", "x", option, value], new StringWriter(), error));
        Assert.Contains(option, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_timer_that_ended_while_the_pc_slept_is_shown_on_waking()
    {
        using var dir = new TempDir();
        var store = new ActivityStore(dir.Path);
        var start = Now.AddMinutes(-40);
        store.Write("t", TimerParser.ToActivity(TimeSpan.FromMinutes(20), start, null));
        Assert.Empty(store.Read(Now));                       // ended 20 minutes ago: gone
        store.NoteWake(Now.AddMinutes(-30), Now);            // …but the PC was asleep then
        Assert.True(TimerParser.IsFinishedPlain(Assert.Single(store.Read(Now)), Now));
        Assert.Equal(0, store.PruneDead(Now));
        Assert.Empty(store.Read(Now.AddSeconds(15)));        // then it leaves like any finished timer
        store.NoteWake(Now.AddMinutes(-10), Now);            // ended before that sleep: stays gone
        Assert.Empty(store.Read(Now));
    }
}
