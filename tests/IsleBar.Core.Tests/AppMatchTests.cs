using IsleBar.Core.Search;
using Xunit;

namespace IsleBar.Core.Tests;

public class AppMatchTests
{
    private static readonly AppEntry[] Apps =
    [
        new("Google Chrome", "Chrome"),
        new("Calculator", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App"),
        new("Calendar", "microsoft.windowscommunicationsapps_8wekyb3d8bbwe!microsoft.windowslive.calendar"),
        new("Visual Studio Code", "Microsoft.VisualStudioCode"),
        new("Notepad", "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App"),
        new("Notepad++", @"{6D809377-6AF0-444B-8957-A3773F02200E}\Notepad++\notepad++.exe"),
        new("Editor", "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App"),
        new("Uninstall Notepad++", @"{6D809377-6AF0-444B-8957-A3773F02200E}\Notepad++\uninstall.exe"),
        new("Everything", @"{6D809377-6AF0-444B-8957-A3773F02200E}\Everything\Everything.exe"),
        new("Everything Read Me", @"{6D809377-6AF0-444B-8957-A3773F02200E}\Everything\Readme.txt"),
        new("IsleBar website", "https://ds3owl.github.io/islebar/"),
        new("Unins IsleBar", @"C:\Users\x\AppData\Local\IsleBar\unins000.exe"),
    ];

    private static string Names(string query, int max = AppMatch.MaxShown)
        => string.Join(" | ", AppMatch.Find(Apps, query, max).Select(a => a.Name));

    [Fact]
    public void Whole_name_then_start_then_word_start()
    {
        Assert.Equal("Notepad | Notepad++ | Editor", Names("notepad"));   // whole name, a longer one starting with it, then the id
        Assert.Equal("Google Chrome", Names("chrome"));                 // a word's start
        Assert.Equal("Calendar | Calculator", Names("cal"));            // both start with it: the shorter name first
        Assert.Equal("Visual Studio Code", Names("code"));
        Assert.Equal("Editor", Names("edit"));
    }

    [Fact]
    public void The_id_finds_apps_whose_names_are_in_another_language()
    {
        AppEntry[] german =
        [
            new("Rechner", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App"),
            new("Ausschneiden und skizzieren", @"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\SnippingTool.exe"),
            new("Chrome Remotedesktop", "Chrome._crx_cmkncekebbplodngbpllndjkfo"),
            new("Google Chrome", "Chrome"),
            new("Microsoft Edge", "MSEdge"),
            new("Terminal", "Microsoft.WindowsTerminal_8wekyb3d8bbwe!App"),
            new("Datei-Explorer", "Microsoft.Windows.Explorer"),
        ];
        string Find(string q) => string.Join(" | ", AppMatch.Find(german, q).Select(a => a.Name));
        Assert.Equal("Rechner", Find("calc"));
        Assert.Equal("Ausschneiden und skizzieren", Find("snippingtool"));
        Assert.Equal("Ausschneiden und skizzieren", Find("snipping"));
        Assert.Equal("Google Chrome | Chrome Remotedesktop", Find("chrome"));   // the app whose id is "Chrome" first
        Assert.Equal("Microsoft Edge", Find("edge"));
        Assert.Equal("Terminal", Find("term"));
        Assert.Equal("Datei-Explorer", Find("explorer"));
        Assert.Equal(string.Empty, Find("windows"));                         // a word every Microsoft id has: no match
        Assert.Equal(string.Empty, Find("w"));                               // one letter: names only (every Microsoft id has a "Windows" word)
    }

    [Fact]
    public void Anywhere_in_the_name_only_for_two_letters_or_more()
    {
        Assert.Equal("Google Chrome", Names("hrom"));
        Assert.Equal(string.Empty, Names("h"));                          // one letter: starts only
        Assert.Equal("Calendar | Calculator | Google Chrome | Visual Studio Code", Names("c", 5));   // names first, then words
    }

    [Fact]
    public void Uninstallers_readmes_and_links_are_left_out()
    {
        Assert.Equal("Everything", Names("everything"));
        Assert.Equal(string.Empty, Names("website"));
        Assert.Equal(string.Empty, Names("unins"));
        Assert.DoesNotContain("Uninstall", Names("notepad", 10));
    }

    [Fact]
    public void Empty_query_and_limit()
    {
        Assert.Empty(AppMatch.Find(Apps, "  "));
        Assert.Single(AppMatch.Find(Apps, "notepad", 1));
        Assert.True(AppMatch.Find(Apps, "e", 10).Count <= 10);
    }

    [Fact]
    public void Setting_on_by_default_and_remembered()
    {
        Assert.True(new IsleBar.Core.Configuration.IsleBarSettings().SearchApps);
        Assert.True(IsleBar.Core.Configuration.SettingsCodec.FromJson(new System.Text.Json.Nodes.JsonObject()).SearchApps);
        var raw = new System.Text.Json.Nodes.JsonObject();
        IsleBar.Core.Configuration.SettingsCodec.Apply(new IsleBar.Core.Configuration.IsleBarSettings { SearchApps = false }, raw);
        Assert.False(IsleBar.Core.Configuration.SettingsCodec.FromJson(raw).Clone().SearchApps);
    }

    [Fact]
    public void Same_name_twice_shows_once()
    {
        AppEntry[] twice = [new("Spotify", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"), new("Spotify", @"C:\x\Spotify.exe")];
        Assert.Single(AppMatch.Find(twice, "spot"));
    }
}
