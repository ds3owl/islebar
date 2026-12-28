using System.Text.RegularExpressions;

namespace IsleBar.Core.Search;

/// <summary>An app from the Start menu's app list (shell:AppsFolder): its name, and the id that opens it.</summary>
/// <param name="Name">What the Start menu shows, in the Windows display language.</param>
/// <param name="Id">The app's id inside AppsFolder: a packaged app's AUMID ("…!App"), or for a desktop app the AppUserModelID
/// or target path of its Start menu shortcut. <c>shell:AppsFolder\{Id}</c> opens it.</param>
public sealed record AppEntry(string Name, string Id);

/// <summary>
/// File search shows matching apps above the files (user 12-09 — the taskbar search box is mostly used to open apps by
/// name, and with only files the bar had lost that). Ranking is by how the name starts, like the Start menu's own search.
/// The app's id counts too: on a German Windows the Calculator is "Rechner", but "calc" should still find it — its id is
/// "Microsoft.WindowsCalculator_…!App" — and "snippingtool" finds the Snipping Tool through SnippingTool.exe.
/// </summary>
public static class AppMatch
{
    /// <summary>At most this many apps go above the files, so the files the person may be looking for stay in the list.</summary>
    public const int MaxShown = 3;

    /// <summary>
    /// Entries in the Start menu's list that are not apps people search for: uninstallers, readme files and web links put in
    /// the Start menu by installers.
    /// </summary>
    public static bool IsApp(AppEntry app)
    {
        if (string.IsNullOrWhiteSpace(app.Name) || string.IsNullOrWhiteSpace(app.Id))
        {
            return false;
        }

        var id = app.Id.Trim();
        if (id.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || id.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var file = FileName(id);
        // "Uninstall X" and its unins000.exe / uninstall.exe — but not apps that are uninstallers themselves ("Revo Uninstaller"),
        // which could never be found (review 12-22)
        if (System.Text.RegularExpressions.Regex.IsMatch(file, @"^(unins\d*|uninst(all)?)\.(exe|lnk)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)
            || System.Text.RegularExpressions.Regex.IsMatch(app.Name, @"\buninstall\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
        {
            return false;
        }

        return Extension(file) is not (".txt" or ".pdf" or ".htm" or ".html" or ".chm" or ".url" or ".rtf" or ".ini" or ".log" or ".xml" or ".md" or ".hlp");
    }

    /// <summary>The apps that match <paramref name="query"/>, best first, without duplicate names.</summary>
    public static IReadOnlyList<AppEntry> Find(IEnumerable<AppEntry> apps, string query, int max = MaxShown)
    {
        var q = query.Trim();
        if (q.Length == 0 || max <= 0)
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return apps
            .Where(IsApp)
            .Select(a => (App: a, Score: Score(a, q)))
            .Where(x => x.Score >= 0)
            .OrderBy(x => x.Score)
            .ThenBy(x => x.App.Name.Length)
            .ThenBy(x => x.App.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.App)
            .Where(a => seen.Add(a.Name.Trim()))
            .Take(max)
            .ToList();
    }

    /// <summary>
    /// 0 = the whole name; 1 = the whole id or program file name ("Chrome" is Google Chrome's id, so "chrome" puts it above
    /// "Chrome Remote Desktop"); 2 = the name starts with it; 3 = a word of the name does; 4 = a word of the id does
    /// ("calc" → WindowsCalculator); 5 = anywhere in the name. -1 = no match. A single letter only matches the name's
    /// start or its words, or "c" would bring up every app with a c in it.
    /// </summary>
    public static int Score(AppEntry app, string query)
    {
        var q = query.Trim();
        var byName = NameScore(app.Name, q);
        if (byName == 0 || q.Length == 0)
        {
            return byName;
        }

        var (whole, words) = IdWords(app.Id);
        if (whole.Length > 0 && string.Equals(whole, q, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        if (byName is 2 or 3)
        {
            return byName;
        }

        if (q.Length > 1 && words.Any(w => w.StartsWith(q, StringComparison.OrdinalIgnoreCase)))
        {
            return 4;
        }

        return byName;
    }

    /// <summary>
    /// The name alone: 0 whole, 2 start, 3 a word's start, 5 anywhere (two letters or more), -1 none. The better of two ways to
    /// compare: the Windows language's own rules, and plain letters — in Turkish "i" is not the small "I", so "intellij" didn't find
    /// IntelliJ IDEA (review 12-25).
    /// </summary>
    public static int NameScore(string name, string query)
    {
        var local = NameScore(name, query, StringComparison.CurrentCultureIgnoreCase);
        var plain = NameScore(name, query, StringComparison.OrdinalIgnoreCase);
        return local < 0 || (plain >= 0 && plain < local) ? plain : local;
    }

    private static int NameScore(string name, string query, StringComparison comparison)
    {
        var n = name.Trim();
        var q = query.Trim();
        if (q.Length == 0 || n.Length == 0)
        {
            return -1;
        }

        if (string.Equals(n, q, comparison))
        {
            return 0;
        }

        if (n.StartsWith(q, comparison))
        {
            return 2;
        }

        var at = n.IndexOf(q, comparison);
        while (at > 0)
        {
            if (IsWordBreak(n[at - 1]))
            {
                return 3;
            }

            at = n.IndexOf(q, at + 1, comparison);
        }

        return q.Length > 1 && n.Contains(q, comparison) ? 5 : -1;
    }

    /// <summary>
    /// Readable words in an app's id. A packaged app: its package name ("Microsoft.WindowsCalculator" → Calculator); a program:
    /// its file name ("KakaoTalk.exe" → KakaoTalk, Kakao, Talk); any other id as it is ("Chrome", "Microsoft.Office.WINWORD.EXE.15"
    /// → Office, WINWORD). Vendor words every app shares (Microsoft, Windows) and machine parts (GUIDs, version numbers) are
    /// left out. <c>Whole</c> is the program's file name or the id itself when it is one plain word, else empty.
    /// </summary>
    public static (string Whole, IReadOnlyList<string> Words) IdWords(string id)
    {
        var raw = id.Trim();
        string source;
        var whole = string.Empty;
        if (raw.Contains('!'))
        {
            var package = raw[..raw.IndexOf('!')];
            source = package.Contains('_') ? package[..package.LastIndexOf('_')] : package;
        }
        else if (raw.Contains('\\') || raw.Contains('/'))
        {
            var file = FileName(raw);
            var ext = Extension(file);
            source = ext.Length > 0 ? file[..^ext.Length] : file;
            whole = source;
        }
        else
        {
            source = raw;
            if (Regex.IsMatch(raw, @"^[A-Za-z][A-Za-z0-9+]*$"))
            {
                whole = raw;
            }
        }

        var words = new List<string>();
        foreach (var part in Regex.Split(source, @"[.\-_\s{}]+"))
        {
            if (part.Length < 2 || Regex.IsMatch(part, @"^[0-9A-Fa-f]{6,}$|^\d+$") || Stop.Contains(part))
            {
                continue;
            }

            // camel case: WindowsCalculator → Windows, Calculator; MSEdge → MS, Edge. A part that starts with a vendor word
            // ("WindowsCalculator") is kept only as its other pieces, or "windows" would find every Microsoft app
            var pieces = Regex.Matches(part, @"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|\d+").Select(m => m.Value).ToList();
            if (pieces.Count < 2 || !Stop.Contains(pieces[0]))
            {
                words.Add(part);
            }

            words.AddRange(pieces.Where(w => w.Length > 1 && w != part && !Stop.Contains(w)));
        }

        return (whole, words);
    }

    private static readonly HashSet<string> Stop = new(StringComparer.OrdinalIgnoreCase)
    {
        "microsoft", "windows", "app", "apps", "com", "exe", "autogenerated", "crx", "inc", "ltd", "co",
    };

    private static string FileName(string id)
    {
        var file = id.Replace('/', '\\');
        return file[(file.LastIndexOf('\\') + 1)..];
    }

    private static string Extension(string file)
    {
        var dot = file.LastIndexOf('.');
        return dot <= 0 ? string.Empty : file[dot..].ToLowerInvariant();
    }

    private static bool IsWordBreak(char c) => char.IsWhiteSpace(c) || c is '-' or '_' or '.' or '(' or '[' or '/' or '&' or '+';
}
