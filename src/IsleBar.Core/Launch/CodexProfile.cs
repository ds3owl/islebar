using IsleBar.Core.Configuration;
using Models_ = IsleBar.Core.Models;

namespace IsleBar.Core.Launch;

/// <summary>
/// Codex CLI.
///
/// <para><b>⚠ Needs verification on PC (stage 0 item).</b> Codex CLI is not installed on this server, so
/// the flag strings below have not actually been checked. Look at <c>codex --help</c> once on the PC and,
/// if they differ, fix <b>only the Flags region of this file</b> — the strings are gathered as constants
/// so they can be changed while leaving the build order and option mapping rules alone.</para>
///
/// <para>Three differences from Claude.
/// ① The question goes <b>last</b> (Claude puts it first — because of value-taking options). Codex takes
///    the form <c>codex "question"</c>, so by convention it goes last.
/// ② Resume is a <b>subcommand</b>, so it must come right after the executable.
/// ③ <b>Remote control (rc) has no equivalent.</b> Effort is a config override, <c>-c model_reasoning_effort=…</c>, with the
///    levels each model lists in <c>codex debug models</c> (low…max, ultra — checked on PC 12-02; it was taken for having none).</para>
/// </summary>
public sealed class CodexProfile : IAgentProfile
{
    public static readonly CodexProfile Instance = new();

    private CodexProfile()
    {
    }

    #region Flags — verify with `codex --help` on PC

    /// <summary>Windows executable name.</summary>
    public const string WindowsExecutable = "codex.cmd";

    /// <summary>Resume subcommand. Comes right after the executable.</summary>
    public const string ResumeCommand = "resume";

    /// <summary>Appended after <see cref="ResumeCommand"/> to continue the most recent conversation.</summary>
    public const string ResumeLastFlag = "--last";

    /// <summary>Model selection.</summary>
    public const string ModelFlag = "-m";

    /// <summary>Skips all approvals and sandboxing (equivalent of Claude's bypass).</summary>
    public const string BypassFlag = "--dangerously-bypass-approvals-and-sandbox";

    /// <summary>
    /// Hands approval requests to automatic review (workspace-write sandbox) — equivalent of Claude's auto.
    /// The old <c>--full-auto</c> does not exist in codex-cli 0.153.4 and makes launching fail (checked with <c>codex --help</c> on PC 09-29).
    /// </summary>
    public const string FullAutoFlag = "--approve-for-me";

    /// <summary>Effort, as a one-run config override (accepted by <c>codex</c> and <c>codex resume</c> alike).</summary>
    public const string ConfigFlag = "-c";
    public const string EffortKey = "model_reasoning_effort";

    #endregion

    /// <summary>
    /// Default model list. Short names (<c>sol</c>, <c>astra</c>) cause errors, so full IDs are used.
    /// Editable in settings.
    /// </summary>
    public static readonly IReadOnlyList<string> Models =
        ["gpt-5.6-sol", "gpt-5.6-terra", "gpt-5.6-luna", "gpt-6-astra", "gpt-5.5"];

    public string Name => AgentKind.Codex;

    public string WindowsFileName => WindowsExecutable;

    /// <summary>npm global install location.</summary>
    public IReadOnlyList<string> WindowsFileNames { get; } = [WindowsExecutable, "codex.exe"];

    public IReadOnlyList<string> FallbackRelativePaths { get; } =
        [Path.Combine("AppData", "Roaming", "npm"), Path.Combine(".local", "bin")];

    public IReadOnlyList<string> DefaultModels => Models;

    /// <summary>There is no doc to fetch the model list from — Codex itself is asked instead (<see cref="ModelListArgs"/>).</summary>
    public bool SupportsModelAutoUpdate => false;

    /// <summary>
    /// <c>codex debug models</c> prints Codex's own model catalog (JSON, codex-cli 0.165.0 on PC 12-02) — the list above was
    /// already missing gpt-6.1-terra, gpt-6.1-sol and gpt-6-sol by then. The list above stays as the fallback.
    /// </summary>
    public IReadOnlyList<string>? ModelListArgs { get; } = ["debug", "models"];

    public IReadOnlyList<string> ParseModels(string output) => Models_.ModelCatalog.ParseCodex(output);

    public IReadOnlyDictionary<string, IReadOnlyList<string>> ParseEfforts(string output) => Models_.ModelCatalog.ParseCodexEfforts(output);

    /// <summary>Remote control has no equivalent.</summary>
    public bool Supports(string option) => option switch
    {
        LaunchOptionDefs.Rc => false,
        _ => LaunchOptionDefs.All.Contains(option),
    };

    private static readonly HashSet<string> Subcommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "exec", "e", "review", "login", "logout", "mcp", "mcp-server", "app-server", "completion", "sandbox", "debug", "apply", "a",
        "resume", "fork", "cloud", "features", "help", "generate-ts", "generate-json-schema",
        // Codex 0.179 (12-23)
        "agents", "plugin", "remote-control", "app", "update", "doctor", "queue", "archive", "unarchive", "delete", "migrate-rollouts",
        "migrate-nfs-db", "exec-server",
    };

    public IReadOnlyList<string> BuildArgs(string executablePath, string? question, LaunchOptions options)
        => BuildArgs(executablePath, question, options, Models_.ModelCatalog.NoEfforts);

    public IReadOnlyList<string> BuildArgs(string executablePath, string? question, LaunchOptions options,
        IReadOnlyDictionary<string, IReadOnlyList<string>> efforts)
    {
        ArgumentException.ThrowIfNullOrEmpty(executablePath);
        ArgumentNullException.ThrowIfNull(options);

        var args = new List<string> { executablePath };

        // ① subcommand first (right after the executable)
        switch (options.Session)
        {
            case "continue":
                args.Add(ResumeCommand);
                args.Add(ResumeLastFlag);
                break;
            case "resume":
                args.Add(ResumeCommand);
                break;
            // "new" = no subcommand
        }

        // ② permissions. plan has no Codex equivalent, so nothing is added (default behaviour = ask)
        switch (options.Perm)
        {
            case "bypass": args.Add(BypassFlag); break;
            case "auto": args.Add(FullAutoFlag); break;
            // "plan"/"ask" = add nothing
        }

        // ③ model
        if (options.Model != "default" && options.Model.Length > 0)
        {
            args.Add(ModelFlag);
            args.Add(options.Model);
        }

        // ④ effort: a level the model has (remote control: Supports is false — ignored even if set)
        if (Models_.ModelCatalog.EffortToSend(efforts, options.Model, options.Effort) is { } effort)
        {
            args.Add(ConfigFlag);
            args.Add($"{EffortKey}={effort}");
        }

        // ⑤ question goes last — except for "resume" (the session picker): there the first word after it is the session id, so
        // the question was taken for one and never asked (codex resume [SESSION_ID] [PROMPT] — review 10-03). The picker opens alone.
        var q = (question ?? string.Empty).Trim();
        if (q.Length > 0 && options.Session != "resume")
        {
            // prepend a space so a question like '-v why…' is not read as an option, nor a one-word question like "logout" as
            // Codex's own subcommand (same approach as the Claude version)
            args.Add(q.StartsWith('-') || Subcommands.Contains(q) ? " " + q : q);
        }

        return args;
    }
}
