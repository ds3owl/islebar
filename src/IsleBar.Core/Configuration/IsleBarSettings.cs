using Models_ = IsleBar.Core.Models;

namespace IsleBar.Core.Configuration;

/// <summary>
/// Just the keys we know from the settings file (islebar.json).
/// Unknown keys are preserved as-is by <see cref="ConfigStore"/>, so they are not lost even if absent here.
/// </summary>
public sealed class IsleBarSettings
{
    /// <summary>
    /// These are only the defaults: the file was there but couldn't be read when they were loaded (locked by a backup or antivirus,
    /// no access). A start during such a lock wiped every setting and the history without a trace (review 12-22).
    /// </summary>
    public bool HoldsDefaultsForUnreadableFile { get; internal set; }

    /// <summary>
    /// For defaults that stand in for a file that couldn't be read or was broken: what they were when last in step with the file.
    /// <see cref="ConfigStore.Save"/> then writes only the differences to it. Null for settings that came from the file.
    /// </summary>
    internal IsleBarSettings? LastInFile { get; set; }

    /// <summary>"auto" or a language code from <see cref="Localization.LanguageCatalog"/>.</summary>
    public string Lang { get; set; } = "auto";

    /// <summary>
    /// The agent to launch (<see cref="Launch.AgentKind"/>). <b>Chosen in settings</b>, not in the
    /// quick-launch menu — it is not something changed often (decision 2026-09-29).
    /// </summary>
    public string Agent { get; set; } = Launch.AgentKind.Claude;

    /// <summary>Claude launch options.</summary>
    public LaunchOptions Values { get; set; } = new();

    /// <summary>
    /// Codex launch options. <b>Remembered separately</b> — the two agents use different models
    /// (Claude <c>opus[1m]</c> / Codex <c>gpt-5.6-sol</c>), and effort/remote control do not exist for Codex.
    /// </summary>
    public LaunchOptions CodexValues { get; set; } = new();

    /// <summary>Names of the options pinned to the quick-launch menu.</summary>
    public List<string> Quick { get; set; } = [.. LaunchOptionDefs.DefaultQuick];

    /// <summary>Working folder. Empty string means home.</summary>
    public string Folder { get; set; } = "";

    /// <summary>
    /// Recently used working folders. Remembered so they can be picked right from the bar
    /// (project slash commands only show up when launched from that folder).
    /// </summary>
    public List<string> RecentFolders { get; set; } = [];

    /// <summary>File search (Everything) on/off.</summary>
    public bool Files { get; set; } = true;

    /// <summary>Web search engine (<see cref="Search.WebSearch"/>). "auto" = per-language default.</summary>
    public string WebEngine { get; set; } = Search.WebSearch.Auto;

    /// <summary>Tab order ("claude" · "files" · "web"). The first one is the default mode.</summary>
    public List<string> ModeOrder { get; set; } = [.. Localization.BarModes.DefaultOrder.Select(Localization.BarModes.Key)];

    /// <summary>
    /// Modes removed from the Tab order (user feedback 09-30: wanted to be able to remove and add Tab-order entries). File search has long been toggled via <see cref="Files"/>, so
    /// only Claude and web go here. Not all can be turned off (the settings window prevents turning off the last one).
    /// </summary>
    public List<string> ModesOff { get; set; } = [];

    /// <summary>Pomodoro focus, short break, long break (minutes). User feedback 09-30: asked how to change the durations.</summary>
    public int PomodoroFocus { get; set; } = 25;

    public int PomodoroBreak { get; set; } = 5;

    public int PomodoroLong { get; set; } = 15;

    /// <summary>
    /// Makes the real search box transparent inside the taskbar (native; injects a module into Explorer). Off by default — since it
    /// goes into Explorer, it is an opt-in feature the user turns on (09-30).
    /// </summary>
    public bool NativeSearchBox { get; set; }

    /// <summary>Music bars follow the actual sound (speaker peak meter) instead of a canned loop. Off by default.</summary>
    public bool AudioBars { get; set; }

    /// <summary>
    /// How long a finished timer stays on the bar, in seconds (issue #6): 10 (the old behaviour, default), 60, a custom time, or
    /// 0 = until you click. Plain timers only — a pomodoro moves to its next phase by itself.
    /// </summary>
    public int TimerDoneHold { get; set; } = 10;

    /// <summary>Longest custom <see cref="TimerDoneHold"/>: 10 hours (600 min, the same cap as timer lengths in settings).</summary>
    public const int MaxTimerDoneHold = 36000;

    /// <summary>Quick timers in the right-click menu (minutes).</summary>
    public List<int> QuickTimers { get; set; } = [5, 25];

    /// <summary>Recent questions, oldest → newest. At most <see cref="History.QuestionHistory.Max"/>.</summary>
    public List<string> History { get; set; } = [];

    /// <summary>Claude model alias list (button order). Auto-updated from the model docs.</summary>
    public List<string> Models { get; set; } = [.. LaunchOptionDefs.DefaultModels];

    /// <summary>
    /// Codex model list. <b>Not auto-updated</b> since there is no doc to fetch — edit it in settings.
    /// </summary>
    public List<string> CodexModels { get; set; } = [.. Launch.CodexProfile.Models];

    /// <summary>When the alias list was last checked (Unix seconds). 0 = never checked.</summary>
    public double ModelsChecked { get; set; }

    /// <summary>
    /// Model lists the agents gave about themselves (<c>agy models</c>, an added agent's list command), by agent — raw ids, effort
    /// variants included (user 12-02). Codex's stays in <see cref="CodexModels"/>. Missing = not asked yet.
    /// </summary>
    public Dictionary<string, List<string>> AgentModels { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The effort levels of each model, by agent, when the agent says (Codex's <c>supported_reasoning_levels</c>, 12-02).
    /// Antigravity's come from its ids; Claude's are <see cref="Models_.ModelCatalog.DefaultEfforts"/>.
    /// </summary>
    public Dictionary<string, Dictionary<string, List<string>>> AgentEfforts { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The names an agent gave its models, by agent (<c>agy models</c>: <c>gemini-pro-orchestrator</c> → "Orchestrator (Carbon)",
    /// user 12-08) — shown for an id that doesn't tell which model it is.
    /// </summary>
    public Dictionary<string, Dictionary<string, string>> AgentModelNames { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Launch options of Antigravity and of the agents the person added, by agent. Claude and Codex keep their own.</summary>
    public Dictionary<string, LaunchOptions> AgentValues { get; set; } = new(StringComparer.Ordinal);

    /// <summary>AI command lines the person added in settings (user 12-02).</summary>
    public List<CustomAgent> CustomAgents { get; set; } = [];

    // ---- System notices (09-30). All on by default — turn off only the unneeded ones in settings. ----

    /// <summary>Charger plugged/unplugged, low battery.</summary>
    public bool NotifyPower { get; set; } = true;

    /// <summary>Bluetooth device connected/disconnected.</summary>
    public bool NotifyBluetooth { get; set; } = true;

    /// <summary>Internet lost/reconnected.</summary>
    public bool NotifyNetwork { get; set; } = true;

    /// <summary>During a Windows focus session.</summary>
    public bool NotifyFocus { get; set; } = true;

    /// <summary>Copy confirmation (masked if it looks like a password).</summary>
    public bool NotifyClipboard { get; set; } = true;

    /// <summary>When CPU/memory stays high for a while.</summary>
    public bool NotifyLoad { get; set; } = true;

    /// <summary>Microphone/camera in use.</summary>
    public bool NotifyPrivacy { get; set; } = true;

    /// <summary>
    /// Pulls Windows notifications (KakaoTalk, mail, etc.) onto the island. Reads all notification content, so off by default (opt-in feature, 09-30).
    /// </summary>
    public bool NotifyToasts { get; set; }

    /// <summary>
    /// Show Windows notifications only on the bar: turns off Windows' own pop-up banners (per app) while <see cref="NotifyToasts"/>
    /// pulls them onto the bar, and puts them back when turned off or when the bar quits (user 10-01). Off by default.
    /// </summary>
    public bool HideToastBanners { get; set; }

    /// <summary>Look for a newer IsleBar on GitHub once a day and say so on the bar (10-01). On by default; sends nothing about the person.</summary>
    public bool CheckUpdates { get; set; } = true;

    /// <summary>
    /// No chime while a full-screen app (game, video, presentation) is in front (10-03). Off by default — some people wait for an
    /// agent while watching or playing and want to hear it. Do Not Disturb is always respected regardless.
    /// </summary>
    public bool MuteChimeFullscreen { get; set; }

    /// <summary>ICS URL for calendar notices. Empty string turns calendar notices off.</summary>
    public string CalendarIcs { get; set; } = "";

    /// <summary>
    /// Command that receives files dropped onto the pill (<c>"executable" args…</c>; file paths are appended). If empty,
    /// dropped files are attached to the prompt instead.
    /// </summary>
    public string DropCommand { get; set; } = "";

    /// <summary>Style (design C1, 09-30): 1-pixel highlight line along the top of the pill + faint border. Most noticeable on a dark taskbar.</summary>
    public bool StyleGlass { get; set; }


    /// <summary>The arrow (⌄) menu shows the AI launch options (issue #3). On by default; hidden anyway with the "None" agent.</summary>
    public bool ArrowAi { get; set; } = true;

    /// <summary>The arrow (⌄) itself, the switch on the "Arrow (⌄) menu" heading — off hides it whatever it would show (user 12-08: emptying the menu was the only way, and not
    /// everyone would find it).</summary>
    public bool ArrowShow { get; set; } = true;

    /// <summary>The arrow (⌄) menu shows quick timers and Pomodoro (issue #3). On by default.</summary>
    public bool ArrowTimers { get; set; } = true;

    /// <summary>
    /// The mouse wheel over the empty input box switches modes, in Tab order (issue #4). Off by default, so the mode never
    /// changes by accident.
    /// </summary>
    public bool WheelModes { get; set; }

    /// <summary>Resting the mouse on the pill for a second opens the recent notices (issue #5). Off by default: the mouse
    /// crosses the taskbar often.</summary>
    public bool RecentHover { get; set; }

    /// <summary>The recent notices include copied items (masked as in the copy notice, issue #5). On by default.</summary>
    public bool RecentClipboard { get; set; } = true;

    /// <summary>File search shows matching apps from the Start menu above the files (user 12-09). On by default.</summary>
    public bool SearchApps { get; set; } = true;

    /// <summary>Border colour of a finished task or timer: "#RRGGBB", or empty for the theme's green (the default).</summary>
    public string BorderDone { get; set; } = "";

    /// <summary>Border colour when an agent needs an answer: "#RRGGBB", or empty for the theme's orange.</summary>
    public string BorderAsk { get; set; } = "";

    /// <summary>Border colour of a warning you must act on (low battery): "#RRGGBB", or empty for the theme's red.</summary>
    public string BorderAlarm { get; set; } = "";

    /// <summary>Border colour while dragging files over the pill: "#RRGGBB", or empty for the Windows accent colour.</summary>
    public string BorderDrop { get; set; } = "";

    /// <summary>An agent is chosen (not "None", issue #2): the Claude mode and the AI settings exist.</summary>
    public bool HasAgent => Agent != Launch.AgentKind.None;

    /// <summary>Launch options for the given agent (created on first use for Antigravity and added agents).</summary>
    public LaunchOptions ValuesFor(string? agent)
    {
        if (agent == Launch.AgentKind.Codex)
        {
            return CodexValues;
        }

        if (agent is null || !HasOwnValues(agent))
        {
            return Values;
        }

        if (!AgentValues.TryGetValue(agent, out var values))
        {
            values = new LaunchOptions();
            AgentValues[agent] = values;
        }

        return values;
    }

    /// <summary>The stored model list for the given agent, as the agent gave it.</summary>
    public IReadOnlyList<string> RawModelsFor(string? agent)
        => agent == Launch.AgentKind.Codex ? CodexModels
            : agent is not null && HasOwnValues(agent) ? (AgentModels.TryGetValue(agent, out var list) ? list : [])
            : Models;

    /// <summary>
    /// The model buttons for the given agent: Antigravity's effort variants folded into one button per model (the effort option
    /// picks the variant); everyone else's list as it is.
    /// </summary>
    public IReadOnlyList<string> ModelsFor(string? agent)
        => agent == Launch.AgentKind.Antigravity ? Models_.ModelCatalog.Families(RawModelsFor(agent)) : RawModelsFor(agent);

    /// <summary>The effort levels of each model of the given agent (model id or, for Antigravity, family → levels).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> EffortLevelsFor(string? agent)
        => agent == Launch.AgentKind.Antigravity ? Models_.ModelCatalog.FamilyEfforts(RawModelsFor(agent))
            : agent is not null && AgentEfforts.TryGetValue(agent, out var map) ? map.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value, StringComparer.Ordinal)
            : Models_.ModelCatalog.NoEfforts;

    /// <summary>The effort list to show for the given agent (every level one of its models has; Claude's own list).</summary>
    public IReadOnlyList<string> EffortChoicesFor(string? agent) => Models_.ModelCatalog.EffortChoices(EffortLevelsFor(agent));

    /// <summary>Stores the effort levels an agent gave about its models (empty = it said nothing: the old ones go).</summary>
    public void SetEfforts(string agent, IReadOnlyDictionary<string, IReadOnlyList<string>> efforts)
    {
        if (efforts.Count == 0)
        {
            AgentEfforts.Remove(agent);
        }
        else
        {
            AgentEfforts[agent] = efforts.ToDictionary(p => p.Key, p => p.Value.ToList(), StringComparer.Ordinal);
        }
    }

    /// <summary>The name an agent gave one of its models, or null.</summary>
    public string? ModelNameFor(string? agent, string model)
        => agent is not null && AgentModelNames.TryGetValue(agent, out var names) && names.TryGetValue(model, out var name) ? name : null;

    /// <summary>Stores the names an agent gave its models (empty = it named none: the old ones go).</summary>
    public void SetModelNames(string agent, IReadOnlyDictionary<string, string> names)
    {
        if (names.Count == 0)
        {
            AgentModelNames.Remove(agent);
        }
        else
        {
            AgentModelNames[agent] = names.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        }
    }

    /// <summary>Stores a model list an agent gave about itself.</summary>
    public void SetRawModels(string agent, IReadOnlyList<string> models)
    {
        if (agent == Launch.AgentKind.Codex)
        {
            CodexModels = [.. models];
        }
        else if (HasOwnValues(agent))
        {
            AgentModels[agent] = [.. models];
        }
    }

    private static bool HasOwnValues(string agent) => agent == Launch.AgentKind.Antigravity || Launch.AgentKind.IsCustom(agent);

    public IsleBarSettings Clone() => new()
    {
        HoldsDefaultsForUnreadableFile = HoldsDefaultsForUnreadableFile,
        LastInFile = LastInFile,
        Lang = Lang,
        Agent = Agent,
        Values = Values.Clone(),
        CodexValues = CodexValues.Clone(),
        Quick = [.. Quick],
        Folder = Folder,
        RecentFolders = [.. RecentFolders],
        Files = Files,
        WebEngine = WebEngine,
        ModeOrder = [.. ModeOrder],
        ModesOff = [.. ModesOff],
        PomodoroFocus = PomodoroFocus,
        PomodoroBreak = PomodoroBreak,
        PomodoroLong = PomodoroLong,
        QuickTimers = [.. QuickTimers],
        TimerDoneHold = TimerDoneHold,
        NativeSearchBox = NativeSearchBox,
        AudioBars = AudioBars,
        History = [.. History],
        Models = [.. Models],
        CodexModels = [.. CodexModels],
        ModelsChecked = ModelsChecked,
        AgentModels = AgentModels.ToDictionary(p => p.Key, p => p.Value.ToList(), StringComparer.Ordinal),
        AgentEfforts = AgentEfforts.ToDictionary(p => p.Key,
            p => p.Value.ToDictionary(q => q.Key, q => q.Value.ToList(), StringComparer.Ordinal), StringComparer.Ordinal),
        AgentModelNames = AgentModelNames.ToDictionary(p => p.Key,
            p => p.Value.ToDictionary(q => q.Key, q => q.Value, StringComparer.Ordinal), StringComparer.Ordinal),
        AgentValues = AgentValues.ToDictionary(p => p.Key, p => p.Value.Clone(), StringComparer.Ordinal),
        CustomAgents = [.. CustomAgents.Select(a => a.Clone())],
        NotifyPower = NotifyPower,
        NotifyBluetooth = NotifyBluetooth,
        NotifyNetwork = NotifyNetwork,
        NotifyFocus = NotifyFocus,
        NotifyClipboard = NotifyClipboard,
        NotifyLoad = NotifyLoad,
        NotifyPrivacy = NotifyPrivacy,
        NotifyToasts = NotifyToasts,
        HideToastBanners = HideToastBanners,
        CheckUpdates = CheckUpdates,
        MuteChimeFullscreen = MuteChimeFullscreen,
        CalendarIcs = CalendarIcs,
        DropCommand = DropCommand,
        StyleGlass = StyleGlass,
        ArrowAi = ArrowAi,
        ArrowShow = ArrowShow,
        ArrowTimers = ArrowTimers,
        WheelModes = WheelModes,
        RecentHover = RecentHover,
        RecentClipboard = RecentClipboard,
        SearchApps = SearchApps,
        BorderDone = BorderDone,
        BorderAsk = BorderAsk,
        BorderAlarm = BorderAlarm,
        BorderDrop = BorderDrop,
    };
}
