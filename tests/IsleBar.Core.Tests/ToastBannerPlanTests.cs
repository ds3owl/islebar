using IsleBar.Core.Configuration;
using IsleBar.Core.SystemWatch;
using Xunit;

namespace IsleBar.Core.Tests;

public sealed class ToastBannerPlanTests
{
    [Fact]
    public void Hides_apps_that_still_show_banners_and_remembers_their_value()
    {
        var current = new Dictionary<string, int?> { ["Chrome"] = null, ["KakaoTalk"] = 1, ["Discord"] = 0 };
        var hide = ToastBannerPlan.ToHide(current, new Dictionary<string, int?>());
        Assert.Equal(2, hide.Count);
        Assert.Null(hide["Chrome"]);
        Assert.Equal(1, hide["KakaoTalk"]);
        Assert.False(hide.ContainsKey("Discord"));   // already silenced by the user — not ours to restore
    }

    [Fact]
    public void Apps_already_in_the_ledger_are_not_recorded_again()
    {
        // after we set Chrome to 0 its current value is 0 anyway, but a ledger entry must never be overwritten with our own 0
        var current = new Dictionary<string, int?> { ["Chrome"] = 1 };
        var ledger = new Dictionary<string, int?> { ["chrome"] = null };
        Assert.Empty(ToastBannerPlan.ToHide(current, ledger));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(null, false)]
    public void Restores_only_while_still_silenced(int? now, bool expected)
        => Assert.Equal(expected, ToastBannerPlan.ShouldRestore(now));

    [Fact]
    public void Ledger_round_trips_including_unset_values()
    {
        var ledger = new Dictionary<string, int?> { ["Chrome"] = null, ["KakaoTalk"] = 1 };
        Assert.True(ToastBannerPlan.TryParse(ToastBannerPlan.Serialize(ledger), out var back));
        Assert.Equal(2, back.Count);
        Assert.Null(back["chrome"]);
        Assert.Equal(1, back["KakaoTalk"]);
    }

    [Theory]
    [InlineData(null)]   // no file yet
    [InlineData("{}")]
    public void A_missing_or_empty_ledger_is_fine(string? json)
    {
        Assert.True(ToastBannerPlan.TryParse(json, out var ledger));
        Assert.Empty(ledger);
    }

    [Theory]
    [InlineData("", 0)]                                            // cut off at the very start
    [InlineData("\0\0\0\0", 0)]                                    // a power cut leaves zeros
    [InlineData("{broken", 0)]
    [InlineData("[]", 0)]
    [InlineData("{\"Chrome\":\"on\"}", 0)]
    [InlineData("{\"Chrome\":null,\"KakaoTalk\":1,\"Sla", 2)]       // a full disk
    [InlineData("{\"Chrome\":null,\"KakaoTalk\":1}\0\0", 2)]
    public void A_broken_ledger_is_not_taken_for_an_empty_one(string json, int readable)
    {
        Assert.False(ToastBannerPlan.TryParse(json, out var ledger));
        Assert.Equal(readable, ledger.Count);
    }

    [Fact]
    public void After_a_broken_ledger_every_silenced_app_gets_its_banners_back()
    {
        ToastBannerPlan.TryParse("{\"Chrome\":null,\"KakaoTalk\":1,\"Sla", out var readable);
        var current = new Dictionary<string, int?> { ["chrome"] = 0, ["KakaoTalk"] = 0, ["Slack"] = 0, ["Teams"] = 1, ["Mail"] = null };
        var ledger = ToastBannerPlan.Recover(readable, current);
        Assert.Equal(3, ledger.Count);
        Assert.Null(ledger["Chrome"]);
        Assert.Equal(1, ledger["KakaoTalk"]);   // what could be read keeps its value
        Assert.Null(ledger["Slack"]);           // what was lost goes back to Windows' default: shown
        Assert.Equal(["Mail", "Teams"], ToastBannerPlan.ToHide(current, ledger).Keys.Order());   // and hiding goes on as usual
    }

    [Fact]
    public void Banners_are_hidden_only_when_toasts_are_pulled_onto_the_bar()
    {
        // hiding Windows banners without showing them on the bar would lose notifications entirely
        var settings = new IsleBarSettings { NotifyToasts = false, HideToastBanners = true };
        Assert.False(SystemWatchOptions.From(settings).HideBanners);
        settings.NotifyToasts = true;
        Assert.True(SystemWatchOptions.From(settings).HideBanners);
    }

    [Fact]
    public void Option_is_off_by_default_and_saved()
    {
        Assert.False(new IsleBarSettings().HideToastBanners);
        var raw = new System.Text.Json.Nodes.JsonObject();
        SettingsCodec.Apply(new IsleBarSettings { HideToastBanners = true }, raw);
        Assert.True(raw["hide_toast_banners"]!.GetValue<bool>());
        Assert.True(SettingsCodec.FromJson(raw).HideToastBanners);
    }
}
