using System.Text.Json.Nodes;
using IsleBar.Core.Configuration;
using IsleBar.Core.Island;
using IsleBar.Core.Launch;
using IsleBar.Core.Localization;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>Issue #2 (the "None" agent) and #3 (what the arrow menu shows).</summary>
public class NoAgentArrowTests
{
    [Fact]
    public void None_is_a_setting_value_but_not_an_agent()
    {
        Assert.True(AgentKind.IsSetting(AgentKind.None));
        Assert.False(AgentKind.IsKnown(AgentKind.None));
        Assert.DoesNotContain(AgentKind.None, AgentKind.All);
        Assert.False(new IsleBarSettings { Agent = AgentKind.None }.HasAgent);
        Assert.True(new IsleBarSettings().HasAgent);
    }

    [Fact]
    public void None_survives_a_save_and_load_and_nonsense_still_falls_back()
    {
        var raw = new JsonObject();
        SettingsCodec.Apply(new IsleBarSettings { Agent = AgentKind.None }, raw);
        Assert.Equal(AgentKind.None, SettingsCodec.FromJson(raw).Agent);
        Assert.Equal(AgentKind.Claude, SettingsCodec.FromJson(JsonNode.Parse("{ \"agent\": \"gemini\" }")!.AsObject()).Agent);
    }

    [Fact]
    public void Without_an_agent_the_AI_mode_is_left_out()
    {
        var order = BarModes.DefaultOrder;
        Assert.Equal([BarMode.Files, BarMode.Web], BarModes.Usable(order, filesOn: true, off: [], agentOn: false));
        Assert.Equal([BarMode.Claude, BarMode.Files, BarMode.Web], BarModes.Usable(order, filesOn: true, off: []));
    }

    [Fact]
    public void Without_an_agent_and_nothing_else_on_web_search_is_left()
    {
        Assert.Equal([BarMode.Web], BarModes.Usable(BarModes.DefaultOrder, filesOn: false, off: ["web"], agentOn: false));
        Assert.Equal([BarMode.Claude], BarModes.Usable(BarModes.DefaultOrder, filesOn: false, off: ["web"], agentOn: true));
    }

    [Fact]
    public void Arrow_menu_shows_both_groups_by_default_and_remembers_the_switches()
    {
        var settings = new IsleBarSettings();
        Assert.True(settings.ArrowAi);
        Assert.True(settings.ArrowTimers);

        var raw = new JsonObject();
        SettingsCodec.Apply(new IsleBarSettings { ArrowAi = false, ArrowTimers = false }, raw);
        var back = SettingsCodec.FromJson(raw);
        Assert.False(back.ArrowAi);
        Assert.False(back.ArrowTimers);
        Assert.False(back.Clone().ArrowTimers);
    }

    [Theory]
    [InlineData("25m", true)]
    [InlineData("1h 30m", true)]
    [InlineData("\"25m\"", false)]      // in quotes: searched, not a timer
    [InlineData("'25m'", false)]
    [InlineData("25m report", false)]
    public void A_typed_time_is_a_timer_unless_it_is_quoted(string text, bool timer)
        => Assert.Equal(timer, TimerParser.TryParse(text, out _));
}
