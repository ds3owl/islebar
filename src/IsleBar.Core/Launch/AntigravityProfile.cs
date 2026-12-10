using IsleBar.Core.Configuration;
using IsleBar.Core.Models;

namespace IsleBar.Core.Launch;

/// <summary>
/// Google's Antigravity CLI (<c>agy</c>, 1.5.21 on PC 12-02) — Gemini's command line for personal accounts since 2026-06-18.
/// Flags from <c>agy --help</c> and antigravity.google/docs/cli/reference:
/// <list type="bullet">
/// <item>question: <c>-i "…"</c> (runs it and stays in the session, like <c>claude "…"</c>)</item>
/// <item>session: continue = <c>-c</c>; no "pick" (<see cref="LaunchOptionDefs.SessionChoicesFor"/>) — one chosen before runs as new</item>
/// <item>permissions: bypass = <c>--dangerously-skip-permissions</c>, auto = <c>--mode auto</c>, plan = <c>--mode plan</c>,
/// ask = the "default" mode — it can't be given with <c>--mode</c>, so it goes in as a one-run setting; since 1.5.7 agy itself
/// starts in "auto" where it can. The default mode alone asked only before commands and wrote files unasked (agy 1.5.22, PC
/// 12-02), so the setting also holds the strict tool permission, under which file edits ask too
/// (<c>--settings {"agentMode":"","toolPermission":"strict"}</c>)</item>
/// <item>model: <c>--model &lt;id or family&gt;</c>, effort: <c>--effort low…max</c> (only levels the model has — see
/// <see cref="ModelCatalog.EffortToSend"/>), remote control: <c>--remote-control</c></item>
/// </list>
/// </summary>
public sealed class AntigravityProfile : IAgentProfile
{
    public static readonly AntigravityProfile Instance = new();

    private AntigravityProfile()
    {
    }

    public const string WindowsExecutable = "agy.exe";
    public const string PromptFlag = "-i";
    public const string ContinueFlag = "-c";
    public const string BypassFlag = "--dangerously-skip-permissions";
    public const string ModeFlag = "--mode";
    public const string SettingsFlag = "--settings";
    public const string AskSettings = "{\"agentMode\":\"\",\"toolPermission\":\"strict\"}";
    public const string ModelFlag = "--model";
    public const string EffortFlag = "--effort";
    public const string RcFlag = "--remote-control";

    public string Name => AgentKind.Antigravity;

    public string WindowsFileName => WindowsExecutable;

    /// <summary>Where Google's installer puts it (<c>%LOCALAPPDATA%\agy\bin</c>), if PATH doesn't have it yet.</summary>
    public IReadOnlyList<string> FallbackRelativePaths { get; } = [Path.Combine("AppData", "Local", "agy", "bin")];

    /// <summary>Nothing until <c>agy models</c> has answered — "default" (agy's own choice) works meanwhile.</summary>
    public IReadOnlyList<string> DefaultModels { get; } = [];

    /// <summary>The list comes from the agent itself, not from docs.</summary>
    public bool SupportsModelAutoUpdate => false;

    public IReadOnlyList<string>? ModelListArgs { get; } = ["models"];

    /// <summary>Raw ids, effort variants included — the buttons group them (<see cref="ModelCatalog.Families"/>).</summary>
    public IReadOnlyList<string> ParseModels(string output) => ModelCatalog.ParseLines(output);

    /// <summary>The name after each id — shown for the ids that don't tell which model they are (user 12-08).</summary>
    public IReadOnlyDictionary<string, string> ParseNames(string output) => ModelCatalog.ParseLineNames(output);

    /// <summary>All five options exist.</summary>
    public bool Supports(string option) => LaunchOptionDefs.All.Contains(option);

    public IReadOnlyList<string> BuildArgs(string executablePath, string? question, LaunchOptions options)
        => BuildArgs(executablePath, question, options, ModelCatalog.NoEfforts);

    /// <param name="efforts">The levels of each model family (from the ids <c>agy models</c> gave), to pick one it really has.</param>
    public IReadOnlyList<string> BuildArgs(string executablePath, string? question, LaunchOptions options,
        IReadOnlyDictionary<string, IReadOnlyList<string>> efforts)
    {
        ArgumentException.ThrowIfNullOrEmpty(executablePath);
        ArgumentNullException.ThrowIfNull(options);

        var args = new List<string> { executablePath };
        if (options.Session == "continue")
        {
            args.Add(ContinueFlag);
        }

        switch (options.Perm)
        {
            case "bypass": args.Add(BypassFlag); break;
            case "auto": args.Add(ModeFlag); args.Add("auto"); break;
            case "plan": args.Add(ModeFlag); args.Add("plan"); break;
            case "ask": args.Add(SettingsFlag); args.Add(AskSettings); break;
        }

        var model = options.Model is { Length: > 0 } m && m != "default" ? m : null;
        if (model is not null)
        {
            args.Add(ModelFlag);
            args.Add(model);
        }

        // only a level the model has — agy refuses the others and the session would end at once (PC 12-02); none when the id
        // already names one (gemini-4-hydrogen-low)
        if (ModelCatalog.EffortToSend(efforts, model, options.Effort) is { } effort && ModelCatalog.FamilyOf(model ?? string.Empty) is null)
        {
            args.Add(EffortFlag);
            args.Add(effort);
        }

        if (options.Rc)
        {
            args.Add(RcFlag);
        }

        // "resume" (chosen before agy lost it) starts new: "-i /resume" went to the model as a question (PC 12-02)
        var q = (question ?? string.Empty).Trim();
        if (q.Length > 0)
        {
            args.Add(PromptFlag);
            args.Add(q.StartsWith('-') ? " " + q : q);   // "-v why…" must stay the question, not become an option
        }

        return args;
    }
}
