using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using IsleBar.Core.Launch;

namespace IsleBar.Core.Island;

/// <summary>What a running Claude Code session does.</summary>
public enum ClaudeStatus
{
    /// <summary>Not said, or a word this version of the bar doesn't know.</summary>
    Unknown,

    /// <summary>A turn is running, also while a command it was allowed to run does.</summary>
    Busy,

    /// <summary>It waits for an answer.</summary>
    Waiting,

    /// <summary>The turn is over.</summary>
    Idle,
}

/// <summary>One running session.</summary>
/// <param name="Id">Its session id, the one its hooks report.</param>
public sealed record ClaudeSession(string Id, ClaudeStatus Status);

/// <summary>
/// Claude Code's own list of its running sessions, <c>claude agents --json</c>: its documented way to tell another program what a
/// session does. Everything else a session says about itself (hooks, record) is silent at the moment a permission is given.
/// </summary>
public static class ClaudeSessions
{
    public static IReadOnlyList<string> VersionArgs { get; } = ["--version"];

    public static IReadOnlyList<string> ListArgs { get; } = ["agents", "--json"];

    /// <summary>The first version documented to have the list. An older one may take the word "agents" for a prompt.</summary>
    private static readonly Version First = new(2, 1, 162);

    /// <summary>
    /// The version in what <c>claude --version</c> prints ("2.1.358 (Claude Code)"), also with a notice of other lines around it. The
    /// lowest if several lines begin with one: the notice may tell of a newer version. Null if none does.
    /// </summary>
    public static Version? VersionIn(string? output)
        => Regex.Matches(output ?? string.Empty, @"^[ \t]*([0-9]{1,6})\.([0-9]{1,6})\.([0-9]{1,6})(?![0-9])", RegexOptions.Multiline)
            .Select(found => new Version(Number(found.Groups[1]), Number(found.Groups[2]), Number(found.Groups[3])))
            .Min();

    /// <summary>Whether the Claude Code that printed this has the list. Not known counts as no.</summary>
    public static bool HasList(string? versionOutput) => VersionIn(versionOutput) is { } version && version >= First;

    /// <summary>
    /// What tells one Claude Code from another that is installed in its place later: the command with the time and the length of its
    /// program, behind a link those of the file it leads to. Null if they can't be read right now.
    /// </summary>
    /// <param name="command">How it is started, without arguments. With node, the script comes last.</param>
    public static string? Installed(IReadOnlyList<string> command)
    {
        ArgumentNullException.ThrowIfNull(command);
        try
        {
            var program = new FileInfo(command[^1]);
            program = program.ResolveLinkTarget(returnFinalTarget: true) as FileInfo ?? program;
            return string.Join('\n', [.. command, program.FullName, program.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture),
                program.Length.ToString(CultureInfo.InvariantCulture)]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The sessions in the list, which begins with the first line that begins with "[": a warning may come before it. Null if there is
    /// none. Rows without a session id are left out. Never throws.
    /// </summary>
    public static IReadOnlyList<ClaudeSession>? Parse(string? printed)
    {
        // colour codes are never part of JSON: a text in it would have them escaped
        var text = Regex.Replace(printed ?? string.Empty, @"\x1b\[[0-9;]*m", string.Empty);
        if (Regex.Match(text, @"^[ \t]*\[", RegexOptions.Multiline) is not { Success: true } list)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(text[list.Index..]);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var sessions = new List<ClaudeSession>();
            foreach (var row in doc.RootElement.EnumerateArray())
            {
                if (row.ValueKind == JsonValueKind.Object && Text(row, "sessionId") is { } id && !string.IsNullOrWhiteSpace(id))
                {
                    sessions.Add(new ClaudeSession(id, StatusIn(row)));
                }
            }

            return sessions;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return null;   // no JSON; the latter: half an emoji in it
        }
    }

    /// <summary>
    /// What the list says about the session an item of the pill belongs to. A conversation open in two terminals has two rows: a question
    /// in one of them is a question, and otherwise they have to agree.
    /// </summary>
    /// <param name="item">The item's id (<see cref="AgentHook.IdFor"/>).</param>
    public static ClaudeStatus StatusOf(IReadOnlyList<ClaudeSession> sessions, string item)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        var said = sessions.Where(s => string.Equals(AgentHook.IdFor(AgentKind.Claude, s.Id), item, StringComparison.OrdinalIgnoreCase))
            .Select(s => s.Status).Distinct().ToList();
        return said.Contains(ClaudeStatus.Waiting) ? ClaudeStatus.Waiting
            : said.Count == 1 ? said[0]
            : ClaudeStatus.Unknown;
    }

    private static ClaudeStatus StatusIn(JsonElement row) => Text(row, "status") switch
    {
        "busy" => ClaudeStatus.Busy,
        "idle" => ClaudeStatus.Idle,
        // a menu the person opened (/model, /config) is no question of the agent's, and closing it answers none
        "waiting" when Text(row, "waitingFor") == "dialog open" => ClaudeStatus.Unknown,
        "waiting" => ClaudeStatus.Waiting,
        _ => ClaudeStatus.Unknown,
    };

    private static string? Text(JsonElement row, string key)
    {
        try
        {
            return row.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (InvalidOperationException)
        {
            return null;   // half an emoji: not a text .NET can hold
        }
    }

    private static int Number(Group digits) => int.Parse(digits.Value, CultureInfo.InvariantCulture);
}
