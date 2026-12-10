using IsleBar.Core.Configuration;

namespace IsleBar.Core.Launch;

/// <summary>Agent name. Stored in the settings file as-is.</summary>
public static class AgentKind
{
    public const string Claude = "claude";
    public const string Codex = "codex";

    /// <summary>
    /// Google's Antigravity CLI (<c>agy</c>) — the Gemini models' command line since Gemini CLI was replaced for personal accounts
    /// (2026-06-18). Its model list comes from <c>agy models</c>, so whatever that account may use shows up (user 12-02).
    /// </summary>
    public const string Antigravity = "antigravity";

    /// <summary>Everything selectable in settings (order = settings screen order).</summary>
    public static readonly IReadOnlyList<string> All = [Claude, Codex, Antigravity];

    public static bool IsKnown(string? value) => value is Claude or Codex or Antigravity;

    /// <summary>Prefix of the ids of agents the person added themselves ("custom-1"…, see <see cref="Configuration.CustomAgent"/>).</summary>
    public const string CustomPrefix = "custom-";

    /// <summary>Whether the value names an agent the person added (its definition lives in the settings).</summary>
    public static bool IsCustom(string? value)
        => value is { Length: > 7 and <= 40 } v && v.StartsWith(CustomPrefix, StringComparison.Ordinal)
           && v[CustomPrefix.Length..].All(char.IsAsciiLetterOrDigit);

    /// <summary>
    /// The agent's name on the island ("Claude done", "Antigravity working"). A name pushed by another tool (<c>islebar push
    /// --agent "OpenCode"</c>) is shown as given; nothing at all means Claude, as before.
    /// </summary>
    public static string Label(string? agent) => agent?.Trim() switch
    {
        null or "" => "Claude",
        var a when a.Equals(Claude, StringComparison.OrdinalIgnoreCase) => "Claude",
        var a when a.Equals(Codex, StringComparison.OrdinalIgnoreCase) => "Codex",
        var a when a.Equals(Antigravity, StringComparison.OrdinalIgnoreCase) => "Antigravity",
        var a => a.Length <= 24 ? a : a[..24],
    };

    /// <summary>
    /// "No AI" in the agent choice (issue #2): the Claude mode, the AI options in the arrow menu and the AI settings are hidden;
    /// search, notices, music and timers keep working. Not an agent — <see cref="All"/> and <see cref="IsKnown"/> leave it out.
    /// </summary>
    public const string None = "none";

    /// <summary>A value the agent setting may hold: an agent, one the person added, or <see cref="None"/>.</summary>
    public static bool IsSetting(string? value) => IsKnown(value) || IsCustom(value) || value == None;
}

/// <summary>
/// Represents one kind of agent to launch. Executable name, argument building and model list
/// differ per agent, so they are grouped here.
///
/// Options (permissions, session, model, effort, remote control) <b>may have no equivalent for some agents.</b>
/// For such options <see cref="Supports"/> returns false and they are not added to the arguments.
/// The settings screen uses this to hide those items.
/// </summary>
public interface IAgentProfile
{
    /// <summary>The <see cref="AgentKind"/> value.</summary>
    string Name { get; }

    /// <summary>Executable file name to look for on Windows.</summary>
    string WindowsFileName { get; }

    /// <summary>
    /// Every file name it can have on Windows, the usual one first — an npm install is a <c>.cmd</c>, the native one an
    /// <c>.exe</c> (an npm-installed Claude Code was never found — review 10-03).
    /// </summary>
    IReadOnlyList<string> WindowsFileNames => [WindowsFileName];

    /// <summary>
    /// The last place to look when the executable is not found on PATH.
    /// A relative path appended to <c>%USERPROFILE%</c>.
    /// </summary>
    IReadOnlyList<string> FallbackRelativePaths { get; }

    /// <summary>Default used when the settings have no model alias list.</summary>
    IReadOnlyList<string> DefaultModels { get; }

    /// <summary>
    /// Whether model aliases can be fetched automatically from docs.
    /// Claude parses the model docs to update them, but Codex has no such doc and uses a fixed list.
    /// </summary>
    bool SupportsModelAutoUpdate { get; }

    /// <summary>
    /// The command, after the executable, that prints the models this person may use — null when the agent has none (Claude: its
    /// aliases come from the docs instead). Asking the agent itself means a new model needs no IsleBar update (user 12-02).
    /// </summary>
    IReadOnlyList<string>? ModelListArgs => null;

    /// <summary>Turns that command's output into the model list (button order). Empty when it can't be read.</summary>
    IReadOnlyList<string> ParseModels(string output) => [];

    /// <summary>The names the same output gives the models (agy: "Orchestrator (Carbon)"). Empty when it gives none.</summary>
    IReadOnlyDictionary<string, string> ParseNames(string output) => new Dictionary<string, string>();

    /// <summary>The effort levels each model has, when the same output tells them (Codex). Empty otherwise.</summary>
    IReadOnlyDictionary<string, IReadOnlyList<string>> ParseEfforts(string output) => Models.ModelCatalog.NoEfforts;

    /// <summary>Whether this agent uses the given option name from <see cref="LaunchOptionDefs"/>.</summary>
    bool Supports(string option);

    /// <summary>
    /// Builds the argument list. The first element is <paramref name="executablePath"/> as-is.
    /// </summary>
    IReadOnlyList<string> BuildArgs(string executablePath, string? question, LaunchOptions options);

    /// <summary>
    /// The same, knowing the effort levels each model has (<see cref="IsleBarSettings.EffortLevelsFor"/>) — a level the chosen
    /// model lacks is lowered to one it has.
    /// </summary>
    IReadOnlyList<string> BuildArgs(string executablePath, string? question, LaunchOptions options,
        IReadOnlyDictionary<string, IReadOnlyList<string>> efforts) => BuildArgs(executablePath, question, options);
}
