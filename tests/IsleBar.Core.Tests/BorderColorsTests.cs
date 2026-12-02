using System.Text.Json.Nodes;
using IsleBar.Core.Configuration;
using IsleBar.Core.Ui;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>Border colours chosen in settings (done · needs an answer · warning · drop).</summary>
public class BorderColorsTests
{
    [Theory]
    [InlineData("#10893E", "#10893E")]
    [InlineData(" #ff5f57 ", "#FF5F57")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("10893E", "")]
    [InlineData("#12345", "")]
    [InlineData("#GGGGGG", "")]
    [InlineData("red", "")]
    public void Only_hash_and_six_hex_digits_are_a_colour(string? input, string stored)
        => Assert.Equal(stored, BorderColors.Normalize(input));

    [Fact]
    public void Parsed_colour_has_the_right_channels()
    {
        Assert.True(BorderColors.TryParse("#C26A00", out var c));
        Assert.Equal(new Rgb(0xC2, 0x6A, 0x00), c);
        Assert.Equal("#C26A00", BorderColors.Format(c));
    }

    [Fact]
    public void Default_is_empty_so_the_theme_colours_stay()
    {
        var s = new IsleBarSettings();
        Assert.Equal("", s.BorderDone);
        Assert.Equal("", s.BorderAsk);
        Assert.Equal("", s.BorderAlarm);
        Assert.Equal("", s.BorderDrop);
        Assert.Equal("", SettingsCodec.FromJson(new JsonObject()).BorderDone);
    }

    [Fact]
    public void Chosen_colours_are_remembered_and_nonsense_falls_back_to_default()
    {
        var raw = new JsonObject();
        SettingsCodec.Apply(new IsleBarSettings { BorderDone = "#e3008c", BorderAsk = "#0078D4", BorderAlarm = "", BorderDrop = "#7A7574" }, raw);
        var back = SettingsCodec.FromJson(raw).Clone();
        Assert.Equal("#E3008C", back.BorderDone);
        Assert.Equal("#0078D4", back.BorderAsk);
        Assert.Equal("", back.BorderAlarm);
        Assert.Equal("#7A7574", back.BorderDrop);

        var odd = SettingsCodec.FromJson(JsonNode.Parse("{ \"border_done\": \"green\", \"border_ask\": 5 }")!.AsObject());
        Assert.Equal("", odd.BorderDone);
        Assert.Equal("", odd.BorderAsk);
    }

    [Fact]
    public void Presets_are_all_valid_and_different()
    {
        Assert.All(BorderColors.Presets, p => Assert.Equal(p, BorderColors.Normalize(p)));
        Assert.Equal(BorderColors.Presets.Count, BorderColors.Presets.Distinct().Count());
    }
}
