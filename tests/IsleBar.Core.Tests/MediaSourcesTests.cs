using IsleBar.Core.Island;
using Xunit;

namespace IsleBar.Core.Tests;

public class MediaSourcesTests
{
    [Theory]
    [InlineData("chrome.exe")]
    [InlineData("Chrome")]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe")]
    [InlineData("MSEdge")]
    [InlineData("msedge.exe")]
    [InlineData("Microsoft.MicrosoftEdge_8wekyb3d8bbwe!MicrosoftEdge")]
    [InlineData("Microsoft.MicrosoftEdge.Stable_8wekyb3d8bbwe!App")]
    [InlineData("Chrome.UserData.Profile1")]
    [InlineData("OperaSoftware.OperaGXWebBrowser.1700000000")]
    [InlineData("TheBrowserCompany.Arc_ttt1ap7aakyb4!Arc")]
    [InlineData("DuckDuckGo.DesktopBrowser_ya2fgkz3nks94!App")]
    [InlineData("firefox.exe")]
    [InlineData("308046B0AF4A39CB")]   // Firefox from its installer: a hash of the install folder (this one is C:\Program Files\Mozilla Firefox)
    [InlineData("E7CF176E110C211B")]   // the same, 32-bit
    [InlineData("8046B0AF4A39CB")]     // leading zeros aren't written
    [InlineData("308046B0AF4A39CB;PrivateBrowsingAUMID")]
    [InlineData("Mozilla.Firefox_n80bbvh6b1yt2!App")]            // Microsoft Store
    [InlineData("Mozilla.MozillaFirefox_jag0gd4e3s9p2!App")]     // Mozilla's own package
    public void Browser_detection(string appId)
        => Assert.True(MediaSources.IsBrowser(appId));

    [Theory]
    [InlineData("Spotify.exe")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify")]
    [InlineData("Melon.exe")]
    [InlineData("AppleInc.AppleMusicWin_nzyj5cx40ttqa!App")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic")]
    [InlineData("foobar2000.exe")]
    [InlineData("TIDALMusic.TIDAL")]
    [InlineData("DEADBEEF")]                    // a short name that happens to be hex isn't a Firefox hash
    [InlineData("308046b0af4a39cb")]            // Firefox writes capitals
    [InlineData("308046B0AF4A39CB.exe")]
    [InlineData("")]
    [InlineData(null)]
    public void Music_apps_are_not_browsers(string? appId)
        => Assert.False(MediaSources.IsBrowser(appId));
}
