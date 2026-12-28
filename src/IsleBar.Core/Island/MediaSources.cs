namespace IsleBar.Core.Island;

/// <summary>
/// Classifies the playback source shown on the music island. <b>Browser playback (YouTube etc.) is excluded</b> — music apps only
/// (user feedback 09-30: internet playback was showing up too; apply it to music apps only).
/// Windows reports the source as an app ID (e.g. <c>chrome.exe</c>, <c>Chrome</c>, <c>MSEdge</c>,
/// <c>SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify</c>). Music apps are too varied to allow-list,
/// so browsers are filtered by a list instead.
/// </summary>
public static class MediaSources
{
    private static readonly string[] BrowserNames =
    [
        "chrome", "msedge", "edge", "firefox", "opera", "brave", "whale", "vivaldi", "iexplore", "arc", "chromium", "waterfox",
    ];

    /// <summary>Browsers from a package (Store): the app ID ends in "!App" for most, so only the package name tells which one it is.</summary>
    private static readonly string[] BrowserPackages = ["Mozilla.", "Microsoft.MicrosoftEdge", "DuckDuckGo."];

    /// <summary>What Firefox adds to its app ID while the taskbar shows private windows apart.</summary>
    private const string FirefoxPrivate = ";PrivateBrowsingAUMID";

    /// <summary>
    /// Which session to show: a music app that is playing, else the one Windows calls current (if it is a music app), else the first
    /// music app. Browsers never count: even while one is the current session, music playing in the background is what shows.
    /// Returns its index, or -1 for none.
    /// </summary>
    public static int Pick(IReadOnlyList<(string? AppId, bool Playing)> sessions, string? currentAppId)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        int first = -1, current = -1;
        for (var i = 0; i < sessions.Count; i++)
        {
            var (appId, playing) = sessions[i];
            if (IsBrowser(appId))
            {
                continue;
            }

            if (playing)
            {
                return i;
            }

            first = first < 0 ? i : first;
            current = current < 0 && currentAppId is not null && appId == currentAppId ? i : current;
        }

        return current >= 0 ? current : first;
    }

    /// <summary>Whether the playback comes from a browser.</summary>
    public static bool IsBrowser(string? appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            return false;
        }

        // accepts all of "C:\...\chrome.exe" · "chrome.exe" · "Chrome" · "Microsoft.MicrosoftEdge_8wekyb3d8bbwe!MicrosoftEdge"
        // · "Mozilla.Firefox_n80bbvh6b1yt2!App" · "308046B0AF4A39CB" (Firefox from its installer)
        var name = appId.Trim();
        if (name.EndsWith(FirefoxPrivate, StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^FirefoxPrivate.Length];
        }

        if (IsFirefoxInstall(name)
            || (name.Contains('!', StringComparison.Ordinal) && BrowserPackages.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase))))
        {
            return true;
        }

        var cut = name.LastIndexOfAny(['\\', '/', '!']);
        if (cut >= 0)
        {
            name = name[(cut + 1)..];
        }

        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        name = name.ToLowerInvariant();
        // short names (arc, edge) only on exact match — so unrelated apps like "archive.exe" are not mistaken for browsers
        return name.Contains("microsoftedge", StringComparison.Ordinal)
               || BrowserNames.Any(b => name == b || (b.Length >= 5 && name.StartsWith(b, StringComparison.Ordinal)));
    }

    /// <summary>
    /// Firefox (and what is built from it: LibreWolf, Zen, Waterfox) uses a hash of its install folder as its app ID — a 64-bit number in
    /// capital hex without leading zeros, e.g. 308046B0AF4A39CB for C:\Program Files\Mozilla Firefox (WinTaskbar.cpp, commonupdatedir.cpp).
    /// Its videos were taken for music (review 12-25).
    /// </summary>
    private static bool IsFirefoxInstall(string appId)
        => appId.Length is >= 12 and <= 16 && appId.All(char.IsAsciiHexDigitUpper);
}
