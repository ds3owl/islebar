using System.Text.Json.Nodes;
using IsleBar.Core.Configuration;
using IsleBar.Core.Island;
using IsleBar.Core.SystemWatch;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>Issue #5: the recent notices list.</summary>
public class RecentNoticesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 2, 5, 0, 0, TimeSpan.Zero);

    private static ActivityState Notice(string key, string title, DateTimeOffset at, string? msg = null)
    {
        var n = SystemNotice.Make(title, "", at, msg: msg);
        n.SourcePath = SystemNotice.SourcePrefix + key;
        return n;
    }

    [Fact]
    public void Settings_hover_off_and_copies_in_by_default_and_remembered()
    {
        var s = new IsleBarSettings();
        Assert.False(s.RecentHover);
        Assert.True(s.RecentClipboard);
        var raw = new JsonObject();
        SettingsCodec.Apply(new IsleBarSettings { RecentHover = true, RecentClipboard = false }, raw);
        var back = SettingsCodec.FromJson(raw).Clone();
        Assert.True(back.RecentHover);
        Assert.False(back.RecentClipboard);
    }

    [Fact]
    public void A_notice_is_remembered_once_while_it_shows()
    {
        var recent = new RecentNotices();
        var n = Notice("power-plugged", "Charging", T0);
        recent.Observe([n], true);
        recent.Observe([n], true);
        recent.Observe([n], true);
        Assert.Single(recent.Items);
        Assert.Equal("Charging", recent.Items[0].Title);
    }

    [Fact]
    public void Newest_first_and_every_one_kept()
    {
        var recent = new RecentNotices();
        for (var i = 0; i < 40; i++)
        {
            recent.Observe([Notice("toast:" + i, "Message " + i, T0.AddSeconds(i))], true);
        }

        Assert.Equal(40, recent.Items.Count);   // no count limit: the list scrolls (user 12-06)
        Assert.Equal("Message 39", recent.Items[0].Title);
        Assert.Equal("Message 0", recent.Items[^1].Title);
    }

    [Fact]
    public void Rewritten_text_updates_in_place_but_a_new_start_is_a_new_notice()
    {
        var recent = new RecentNotices();
        recent.Observe([Notice("battery-low", "Battery 20%", T0)], true);
        var rewritten = Notice("battery-low", "Battery 19%", T0);   // same start time: the watcher only rewrote the percent
        rewritten.UpdatedAt = T0.AddMinutes(1);
        recent.Observe([rewritten], true);
        Assert.Single(recent.Items);
        Assert.Equal("Battery 19%", recent.Items[0].Title);

        recent.Observe([Notice("battery-low", "Battery 10%", T0.AddMinutes(5))], true);   // crossed the next level: new start
        Assert.Equal(2, recent.Items.Count);
    }

    [Fact]
    public void Copying_twice_gives_two_entries_and_copies_can_be_left_out()
    {
        var recent = new RecentNotices();
        recent.Observe([Notice("clipboard", "Copied: one", T0)], true);
        recent.Observe([Notice("clipboard", "Copied: two", T0.AddSeconds(2))], true);
        Assert.Equal(2, recent.Items.Count);
        Assert.All(recent.Items, i => Assert.True(i.Clipboard));

        var off = new RecentNotices();
        off.Observe([Notice("clipboard", "Copied: one", T0), Notice("power-plugged", "Charging", T0)], includeClipboard: false);
        Assert.Equal("Charging", Assert.Single(off.Items).Title);

        recent.Observe([Notice("power-plugged", "Charging", T0.AddSeconds(3))], true);
        recent.DropClipboard();
        Assert.Equal("Charging", Assert.Single(recent.Items).Title);
    }

    [Fact]
    public void Clear_empties_it_and_a_notice_still_showing_does_not_come_back()
    {
        var recent = new RecentNotices();
        var n = Notice("focus", "Focus session", T0);
        recent.Observe([n], true);
        var version = recent.Version;
        recent.Clear();
        Assert.Empty(recent.Items);
        Assert.NotEqual(version, recent.Version);
        recent.Observe([n], true);
        Assert.Empty(recent.Items);
        recent.Observe([], true);
        recent.Observe([Notice("focus", "Focus session", T0.AddHours(1))], true);   // a later, new one is remembered
        Assert.Single(recent.Items);
    }

    [Fact]
    public void Only_notices_are_kept_not_music_timers_or_tasks()
    {
        var recent = new RecentNotices();
        var timer = TimerParser.ToActivity(TimeSpan.FromMinutes(5), T0);
        timer.SourcePath = "timer_1";
        recent.Observe([timer, new ActivityState { RawKind = "music", Title = "Song", SourcePath = "media" }], true);
        Assert.Empty(recent.Items);
    }
}
