using System.Text.Json.Nodes;
using IsleBar.Core.Configuration;
using IsleBar.Core.Localization;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>Issue #4: the mouse wheel switches modes.</summary>
public class WheelModesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Off_by_default_and_remembered()
    {
        Assert.False(new IsleBarSettings().WheelModes);
        var raw = new JsonObject();
        SettingsCodec.Apply(new IsleBarSettings { WheelModes = true }, raw);
        Assert.True(SettingsCodec.FromJson(raw).WheelModes);
        Assert.True(SettingsCodec.FromJson(raw).Clone().WheelModes);
        Assert.False(SettingsCodec.FromJson(new JsonObject()).WheelModes);
    }

    [Fact]
    public void Steps_follow_the_order_and_wrap_both_ways()
    {
        List<BarMode> usable = [BarMode.Claude, BarMode.Files, BarMode.Web];
        Assert.Equal(BarMode.Files, BarModes.Step(BarMode.Claude, usable, 1));
        Assert.Equal(BarMode.Claude, BarModes.Step(BarMode.Web, usable, 1));
        Assert.Equal(BarMode.Web, BarModes.Step(BarMode.Claude, usable, -1));
        Assert.Equal(BarMode.Files, BarModes.Step(BarMode.Web, usable, -1));
    }

    [Fact]
    public void Steps_skip_modes_that_are_off()
    {
        List<BarMode> usable = [BarMode.Web, BarMode.Claude];   // files off, web first in the user's order
        Assert.Equal(BarMode.Claude, BarModes.Step(BarMode.Web, usable, 1));
        Assert.Equal(BarMode.Claude, BarModes.Step(BarMode.Files, usable, 1));   // a mode not in the list counts as the first
    }

    [Fact]
    public void One_notch_is_one_step_and_down_means_next()
    {
        var wheel = new WheelSteps();
        Assert.Equal(1, wheel.Add(-120, T0));
        Assert.Equal(-1, wheel.Add(120, T0.AddSeconds(1)));
    }

    [Fact]
    public void Small_deltas_add_up_to_a_notch()
    {
        var wheel = new WheelSteps();
        Assert.Equal(0, wheel.Add(-40, T0));
        Assert.Equal(0, wheel.Add(-40, T0.AddMilliseconds(50)));
        Assert.Equal(1, wheel.Add(-40, T0.AddMilliseconds(100)));
    }

    [Fact]
    public void A_pause_or_a_turn_back_forgets_half_a_notch()
    {
        var wheel = new WheelSteps();
        Assert.Equal(0, wheel.Add(-100, T0));
        Assert.Equal(0, wheel.Add(-100, T0.AddSeconds(1)));     // after a pause: starts again from zero
        Assert.Equal(0, wheel.Add(100, T0.AddSeconds(1.1)));    // turned back: starts again
        Assert.Equal(0, wheel.Add(0, T0.AddSeconds(1.2)));
    }

    [Fact]
    public void A_spinning_wheel_moves_one_mode_at_a_time()
    {
        var wheel = new WheelSteps();
        Assert.Equal(1, wheel.Add(-480, T0));                   // four notches in one event = one step
        Assert.Equal(0, wheel.Add(-120, T0.AddMilliseconds(30)));
        Assert.Equal(1, wheel.Add(-120, T0.AddMilliseconds(200)));
    }
}
