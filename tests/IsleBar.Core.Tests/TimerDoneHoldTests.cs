using System.Text.Json.Nodes;
using IsleBar.Core.Configuration;
using IsleBar.Core.Island;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>Issue #6: how long a finished timer stays, and where it sits next to music and other notices.</summary>
public class TimerDoneHoldTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 14, 0, 0, TimeSpan.Zero);

    /// <summary>A 5-minute timer that ended <paramref name="agoSeconds"/> seconds before <see cref="Now"/>.</summary>
    private static ActivityState Finished(int agoSeconds = 1)
    {
        var timer = TimerParser.ToActivity(TimeSpan.FromMinutes(5), Now.AddMinutes(-5).AddSeconds(-agoSeconds));
        timer.UpdatedAt = Now.AddMinutes(-5).AddSeconds(-agoSeconds);
        return timer;
    }

    private static ActivityState Of(string kind, string? state = null, int agoSeconds = 0) => new()
    {
        RawKind = kind,
        State = state,
        UpdatedAt = Now.AddSeconds(-agoSeconds),
    };

    [Fact]
    public void Finished_plain_timer_is_recognised_but_not_a_running_paused_pomodoro_or_stopwatch_one()
    {
        Assert.True(TimerParser.IsFinishedPlain(Finished(), Now));
        Assert.False(TimerParser.IsFinishedPlain(TimerParser.ToActivity(TimeSpan.FromMinutes(5), Now), Now));
        Assert.False(TimerParser.IsFinishedPlain(TimerParser.Pause(TimerParser.ToActivity(TimeSpan.FromMinutes(5), Now.AddMinutes(-1)), Now), Now.AddHours(1)));
        Assert.False(TimerParser.IsFinishedPlain(TimerParser.ToPomodoro(1, focus: true, Now.AddHours(-1), "Focus", "Break"), Now));
        Assert.False(TimerParser.IsFinishedPlain(TimerParser.ToStopwatch(Now.AddHours(-1), "sw"), Now));
        Assert.False(TimerParser.IsFinishedPlain(Of(ActivityState.KindAgentDone, "done"), Now));
    }

    [Fact]
    public void Default_hold_is_the_old_ten_seconds()
    {
        Assert.Equal(10, new IsleBarSettings().TimerDoneHold);
        Assert.Equal(ActivityStore.TimerDoneLinger, ActivityStore.HoldFor(10));
        Assert.Equal(ActivityStore.TimerDoneLinger, new ActivityStore(Path.GetTempPath()).TimerHold);
    }

    [Theory]
    [InlineData(10, 9, true)]
    [InlineData(10, 11, false)]
    [InlineData(60, 59, true)]
    [InlineData(60, 61, false)]
    [InlineData(0, 6 * 3600, true)]         // until you click: still there after six hours away
    [InlineData(300, 299, true)]
    public void A_finished_timer_stays_as_long_as_the_setting_says(int holdSeconds, int endedAgo, bool alive)
    {
        var timer = TimerParser.ToActivity(TimeSpan.FromMinutes(1), Now.AddMinutes(-1));
        Assert.Equal(alive, ActivityStore.IsAlive(timer, Now.AddMinutes(-1), Now.AddSeconds(endedAgo), ActivityStore.HoldFor(holdSeconds)));
    }

    [Fact]
    public void The_hold_does_not_stretch_a_pomodoro()
    {
        var pomodoro = TimerParser.ToPomodoro(1, focus: true, Now, "Focus", "Break");
        Assert.False(ActivityStore.IsAlive(pomodoro, Now, Now.AddHours(5), ActivityStore.HoldFor(0)));
    }

    [Fact]
    public void Music_keeps_the_pill_and_the_finished_timer_waits_behind_it()
    {
        var music = Of(ActivityState.KindMusic, "run", agoSeconds: 30);
        var timer = Finished();
        var snapshot = IslandSelector.Select([timer, music], Now);
        Assert.Same(music, snapshot.Primary);
        Assert.Equal(1, snapshot.ExtraCount);
        Assert.Same(music, IslandSelector.Select([music, timer], Now).Primary);
    }

    [Fact]
    public void A_running_timer_still_comes_before_music()
    {
        var music = Of(ActivityState.KindMusic, "run");
        var timer = TimerParser.ToActivity(TimeSpan.FromMinutes(5), Now);
        Assert.Same(timer, IslandSelector.Select([music, timer], Now).Primary);
    }

    [Theory]
    [InlineData(ActivityState.KindNotice, null)]                  // a short notice (charging) shows, then the finished timer comes back
    [InlineData(ActivityState.KindAgentPermission, "run")]
    [InlineData(ActivityState.KindError, "error")]
    [InlineData(ActivityState.KindTransfer, "run")]
    public void Notices_permission_errors_and_transfers_still_come_first(string kind, string? state)
    {
        var other = Of(kind, state, agoSeconds: 60);
        Assert.Same(other, IslandSelector.Select([Finished(), other], Now).Primary);
    }

    [Theory]
    [InlineData(ActivityState.KindAgentDone, "done")]
    [InlineData(ActivityState.KindAgentWorking, "run")]
    public void The_finished_timer_comes_before_agent_done_and_working(string kind, string state)
    {
        var timer = Finished(agoSeconds: 120);
        Assert.Same(timer, IslandSelector.Select([Of(kind, state), timer], Now).Primary);
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("60", 60)]
    [InlineData("45", 45)]
    [InlineData("36000", 36000)]
    [InlineData("-5", 10)]             // out of range → default
    [InlineData("36001", 10)]
    [InlineData("1.5", 10)]
    [InlineData("\"60\"", 10)]         // a string is not a number
    public void Setting_is_read_per_key_and_bad_values_fall_back(string json, int expected)
    {
        var raw = JsonNode.Parse($"{{ \"timer_done_hold\": {json}, \"lang\": \"ko\" }}")!.AsObject();
        var settings = SettingsCodec.FromJson(raw);
        Assert.Equal(expected, settings.TimerDoneHold);
        Assert.Equal("ko", settings.Lang);
    }

    [Fact]
    public void Setting_round_trips_and_is_cloned()
    {
        var settings = new IsleBarSettings { TimerDoneHold = 0 };
        var raw = new JsonObject();
        SettingsCodec.Apply(settings, raw);
        Assert.Equal(0, SettingsCodec.FromJson(raw).TimerDoneHold);
        Assert.Equal(0, settings.Clone().TimerDoneHold);
    }
}
