namespace IsleBar.Core.Ui;

/// <summary>
/// Finds the Antigravity mark on the user's own PC — IsleBar ships no Google logo (same rule as <see cref="CodexMark"/>).
/// agy.exe (the CLI) carries no icon, but Google's Antigravity IDE keeps the mark as one-colour SVGs,
/// <c>resources/app/out/media/jetski-logo-black.svg</c> / <c>jetski-logo-white.svg</c> (IDE 2.9.0, checked on the PC 12-07).
/// Null when the IDE is not installed → the bar keeps the Windows glyphs.
/// </summary>
public static class AntigravityMark
{
    /// <summary>Where the IDE keeps the marks, under its install folder.</summary>
    private static readonly string[] MediaFolder = ["resources", "app", "out", "media"];

    /// <summary>Where the IDE installs: per user (winget/the installer's default) and for all users.</summary>
    public static IReadOnlyList<string> DefaultRoots(string localAppData, string programFiles) =>
    [
        Path.Combine(localAppData, "Programs", "Antigravity IDE"),
        Path.Combine(localAppData, "Programs", "Antigravity"),
        Path.Combine(programFiles, "Antigravity IDE"),
        Path.Combine(programFiles, "Antigravity"),
    ];

    /// <summary>
    /// The mark for the theme (black on a light pill, white on a dark one) from the first install that has it, or null.
    /// Never throws — a locked or vanished folder just means "not found".
    /// </summary>
    public static string? Find(IEnumerable<string> roots, bool light)
    {
        var file = light ? "jetski-logo-black.svg" : "jetski-logo-white.svg";
        foreach (var root in roots)
        {
            try
            {
                var svg = Path.Combine([root, .. MediaFolder, file]);
                if (File.Exists(svg))
                {
                    return svg;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // try the next root
            }
        }

        return null;
    }
}
