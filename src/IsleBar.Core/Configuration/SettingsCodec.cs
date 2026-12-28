using System.Text.Json;
using System.Text.Json.Nodes;
using IsleBar.Core.History;
using IsleBar.Core.Launch;
using IsleBar.Core.Localization;

namespace IsleBar.Core.Configuration;

/// <summary>
/// JSON ↔ <see cref="IsleBarSettings"/>. Shape checks are <b>per key</b> — if one key is bad,
/// the rest are kept and only the bad key is reset to default.
/// </summary>
public static class SettingsCodec
{
    // JSON key names (same as the Python version's claude_bar.json)
    private const string KeyLang = "lang";
    private const string KeyValues = "values";
    private const string KeyCodexValues = "codex_values";
    private const string KeyRecentFolders = "recent_folders";
    private const string KeyQuick = "quick";
    private const string KeyFolder = "folder";
    private const string KeyFiles = "files";
    private const string KeyWebEngine = "web_engine";
    private const string KeyModeOrder = "mode_order";
    private const string KeyModesOff = "modes_off";
    private const string KeyPomoFocus = "pomo_focus";
    private const string KeyPomoBreak = "pomo_break";
    private const string KeyPomoLong = "pomo_long";
    private const string KeyQuickTimers = "quick_timers";
    private const string KeyTimerDoneHold = "timer_done_hold";
    private const string KeyArrowAi = "arrow_ai";
    private const string KeyArrowShow = "arrow_show";
    private const string KeyArrowTimers = "arrow_timers";
    private const string KeyWheelModes = "wheel_modes";
    private const string KeyRecentHover = "recent_hover";
    private const string KeyRecentClipboard = "recent_clipboard";
    private const string KeySearchApps = "search_apps";
    private const string KeyBorderDone = "border_done";
    private const string KeyBorderAsk = "border_ask";
    private const string KeyBorderAlarm = "border_alarm";
    private const string KeyBorderDrop = "border_drop";
    private const string KeyNativeSearchBox = "native_searchbox";
    private const string KeyAudioBars = "audio_bars";
    private const string KeyHistory = "history";
    private const string KeyAgent = "agent";
    private const string KeyModels = "models";
    private const string KeyCodexModels = "codex_models";
    private const string KeyModelsChecked = "models_checked";
    private const string KeyAgentModels = "agent_models";
    private const string KeyAgentEfforts = "agent_efforts";
    private const string KeyAgentModelNames = "agent_model_names";
    private const string KeyAgentValues = "agent_values";
    private const string KeyCustomAgents = "custom_agents";
    private const string KeyFlags = "flags";     // very old version
    private const string KeyNotifyPower = "notify_power";
    private const string KeyNotifyBluetooth = "notify_bluetooth";
    private const string KeyNotifyNetwork = "notify_network";
    private const string KeyNotifyFocus = "notify_focus";
    private const string KeyNotifyClipboard = "notify_clipboard";
    private const string KeyNotifyLoad = "notify_load";
    private const string KeyNotifyPrivacy = "notify_privacy";
    private const string KeyNotifyToasts = "notify_toasts";
    private const string KeyHideToastBanners = "hide_toast_banners";
    private const string KeyCheckUpdates = "check_updates";
    private const string KeyMuteChimeFullscreen = "mute_chime_fullscreen";
    private const string KeyCalendarIcs = "calendar_ics";
    private const string KeyDropCommand = "drop_command";
    private const string KeyStyleGlass = "style_glass";

    public static IsleBarSettings FromJson(JsonObject? raw)
    {
        var s = new IsleBarSettings();
        if (raw is null)
        {
            return s;
        }

        if (AsString(raw[KeyLang]) is { } lang && (lang == "auto" || LanguageCatalog.IsKnown(lang)))
        {
            s.Lang = lang;
        }

        if (AsString(raw[KeyAgent]) is { } agent && AgentKind.IsSetting(agent))
        {
            s.Agent = agent;
        }

        if (raw[KeyCodexModels] is JsonArray codexArr)
        {
            var codexModels = StringList(codexArr);
            s.CodexModels = codexModels.Count > 0 ? codexModels : [.. CodexProfile.Models];
        }

        if (AsString(raw[KeyFolder]) is { } folder)
        {
            s.Folder = folder;
        }

        if (AsString(raw[KeyWebEngine]) is { } engine && Search.WebSearch.IsKnown(engine))
        {
            s.WebEngine = engine;
        }

        if (AsBool(raw[KeyFiles]) is { } files)
        {
            s.Files = files;
        }

        s.NotifyPower = AsBool(raw[KeyNotifyPower]) ?? s.NotifyPower;
        s.NotifyBluetooth = AsBool(raw[KeyNotifyBluetooth]) ?? s.NotifyBluetooth;
        s.NotifyNetwork = AsBool(raw[KeyNotifyNetwork]) ?? s.NotifyNetwork;
        s.NotifyFocus = AsBool(raw[KeyNotifyFocus]) ?? s.NotifyFocus;
        s.NotifyClipboard = AsBool(raw[KeyNotifyClipboard]) ?? s.NotifyClipboard;
        s.NotifyLoad = AsBool(raw[KeyNotifyLoad]) ?? s.NotifyLoad;
        s.NotifyPrivacy = AsBool(raw[KeyNotifyPrivacy]) ?? s.NotifyPrivacy;
        s.NotifyToasts = AsBool(raw[KeyNotifyToasts]) ?? s.NotifyToasts;
        s.HideToastBanners = AsBool(raw[KeyHideToastBanners]) ?? s.HideToastBanners;
        s.CheckUpdates = AsBool(raw[KeyCheckUpdates]) ?? s.CheckUpdates;
        s.MuteChimeFullscreen = AsBool(raw[KeyMuteChimeFullscreen]) ?? s.MuteChimeFullscreen;
        if (AsString(raw[KeyCalendarIcs]) is { } ics)
        {
            s.CalendarIcs = ics.Trim();
        }

        if (AsString(raw[KeyDropCommand]) is { } drop)
        {
            s.DropCommand = drop.Trim();
        }

        s.StyleGlass = AsBool(raw[KeyStyleGlass]) ?? s.StyleGlass;
        s.ArrowAi = AsBool(raw[KeyArrowAi]) ?? s.ArrowAi;
        s.ArrowShow = AsBool(raw[KeyArrowShow]) ?? s.ArrowShow;
        s.ArrowTimers = AsBool(raw[KeyArrowTimers]) ?? s.ArrowTimers;
        s.WheelModes = AsBool(raw[KeyWheelModes]) ?? s.WheelModes;
        s.RecentHover = AsBool(raw[KeyRecentHover]) ?? s.RecentHover;
        s.RecentClipboard = AsBool(raw[KeyRecentClipboard]) ?? s.RecentClipboard;
        s.SearchApps = AsBool(raw[KeySearchApps]) ?? s.SearchApps;
        s.BorderDone = Ui.BorderColors.Normalize(AsString(raw[KeyBorderDone]));   // not a colour = default
        s.BorderAsk = Ui.BorderColors.Normalize(AsString(raw[KeyBorderAsk]));
        s.BorderAlarm = Ui.BorderColors.Normalize(AsString(raw[KeyBorderAlarm]));
        s.BorderDrop = Ui.BorderColors.Normalize(AsString(raw[KeyBorderDrop]));

        if (AsDouble(raw[KeyModelsChecked]) is { } checkedAt && checkedAt >= 0 && double.IsFinite(checkedAt))   // infinity can't be written back
        {
            s.ModelsChecked = checkedAt;
        }

        if (raw[KeyModels] is JsonArray modelArr)
        {
            var models = StringList(modelArr);
            s.Models = models.Count > 0 ? models : [.. LaunchOptionDefs.DefaultModels];
        }

        if (raw[KeyHistory] is JsonArray historyArr)
        {
            var history = StringList(historyArr);
            // even if an old file holds more than 51, keep only the most recent
            s.History = history.Count > QuestionHistory.Max
                ? history.GetRange(history.Count - QuestionHistory.Max, QuestionHistory.Max)
                : history;
        }

        s.NativeSearchBox = AsBool(raw[KeyNativeSearchBox]) ?? s.NativeSearchBox;
        s.AudioBars = AsBool(raw[KeyAudioBars]) ?? s.AudioBars;
        s.PomodoroFocus = Minutes(raw[KeyPomoFocus]) ?? s.PomodoroFocus;
        s.PomodoroBreak = Minutes(raw[KeyPomoBreak]) ?? s.PomodoroBreak;
        s.PomodoroLong = Minutes(raw[KeyPomoLong]) ?? s.PomodoroLong;
        if (raw[KeyQuickTimers] is JsonArray quickTimerArr)
        {
            s.QuickTimers = [.. quickTimerArr.Select(Minutes).OfType<int>().Distinct().Take(6)];
        }

        if (AsWhole(raw[KeyTimerDoneHold]) is { } hold && hold >= 0 && hold <= IsleBarSettings.MaxTimerDoneHold)
        {
            s.TimerDoneHold = hold;   // 0 = until you click (issue #6)
        }

        if (raw[KeyModesOff] is JsonArray offArr)
        {
            s.ModesOff = [.. StringList(offArr).Where(k => Localization.BarModes.Parse(k) is { } m && m != Localization.BarMode.Files).Distinct()];
        }

        if (raw[KeyModeOrder] is JsonArray orderArr)
        {
            s.ModeOrder = [.. Localization.BarModes.Normalize(StringList(orderArr)).Select(Localization.BarModes.Key)];
        }

        if (raw[KeyQuick] is JsonArray quickArr)
        {
            var quick = new List<string>();
            foreach (var name in StringList(quickArr))
            {
                if (LaunchOptionDefs.All.Contains(name) && !quick.Contains(name))
                {
                    quick.Add(name);
                }
            }

            s.Quick = quick;   // an empty list is meaningful too (all pins removed)
        }

        if (raw[KeyRecentFolders] is JsonArray recentArr)
        {
            s.RecentFolders = RecentFolders.Normalize(StringList(recentArr));
        }

        if (raw[KeyValues] is JsonObject values)
        {
            ReadValues(values, s.Values, s.Models, raw);
        }

        if (raw[KeyCodexValues] is JsonObject codexValues)
        {
            ReadValues(codexValues, s.CodexValues, s.CodexModels, raw);
        }

        ReadOtherAgents(raw, s);

        // migrate the old "flags" (filled in here rather than read first, so that values win)
        if (raw[KeyValues] is not JsonObject && raw[KeyFlags] is JsonArray flags)
        {
            foreach (var flag in StringList(flags))
            {
                if (flag == "--remote-control") s.Values.Rc = true;
                if (flag == "--resume") s.Values.Session = "resume";
            }
        }

        return s;
    }

    /// <summary>The agents the person added, and Antigravity's and their model lists and launch options (user 12-02).</summary>
    private static void ReadOtherAgents(JsonObject raw, IsleBarSettings s)
    {
        if (raw[KeyCustomAgents] is JsonArray customs)
        {
            foreach (var node in customs)
            {
                if (node is not JsonObject item || AsString(item["id"]) is not { } id || !AgentKind.IsCustom(id)
                    || s.CustomAgents.Any(a => a.Id == id))
                {
                    continue;
                }

                s.CustomAgents.Add(new CustomAgent
                {
                    Id = id,
                    Name = (AsString(item["name"]) ?? string.Empty).Trim(),
                    Command = (AsString(item["command"]) ?? string.Empty).Trim(),
                    ModelArgs = (AsString(item["model_args"]) ?? string.Empty).Trim(),
                    ModelsCommand = (AsString(item["models_command"]) ?? string.Empty).Trim(),
                });
            }
        }

        bool Owns(string agent) => agent == AgentKind.Antigravity || s.CustomAgents.Any(a => a.Id == agent);

        if (raw[KeyAgentModels] is JsonObject lists)
        {
            foreach (var (agent, node) in lists)
            {
                if (Owns(agent) && node is JsonArray arr)
                {
                    s.AgentModels[agent] = [.. StringList(arr).Where(Models.ModelCatalog.IsUsableName).Take(Models.ModelCatalog.MaxModels)];
                }
            }
        }

        if (raw[KeyAgentEfforts] is JsonObject efforts)
        {
            foreach (var (agent, node) in efforts)
            {
                if ((agent == AgentKind.Codex || Owns(agent)) && node is JsonObject byModel)
                {
                    var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                    foreach (var (model, levels) in byModel.Take(Models.ModelCatalog.MaxModels))
                    {
                        if (Models.ModelCatalog.IsUsableName(model) && levels is JsonArray arr
                            && StringList(arr).Where(Models.ModelCatalog.IsEffortName).Take(10).ToList() is { Count: > 0 } list)
                        {
                            map[model] = list;
                        }
                    }

                    if (map.Count > 0)
                    {
                        s.AgentEfforts[agent] = map;
                    }
                }
            }
        }

        if (raw[KeyAgentModelNames] is JsonObject named)
        {
            foreach (var (agent, node) in named)
            {
                if (Owns(agent) && node is JsonObject byModel)
                {
                    var map = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var (model, name) in byModel.Take(Models.ModelCatalog.MaxModels))
                    {
                        if (Models.ModelCatalog.IsUsableName(model) && AsString(name) is { } text && Models.ModelCatalog.IsModelName(text))
                        {
                            map[model] = text;
                        }
                    }

                    if (map.Count > 0)
                    {
                        s.AgentModelNames[agent] = map;
                    }
                }
            }
        }

        if (raw[KeyAgentValues] is JsonObject all)
        {
            foreach (var (agent, node) in all)
            {
                if (Owns(agent) && node is JsonObject values)
                {
                    ReadValues(values, s.ValuesFor(agent), s.ModelsFor(agent), raw);
                }
            }
        }

        if (AgentKind.IsCustom(s.Agent) && !Owns(s.Agent))
        {
            s.Agent = AgentKind.Claude;   // an added agent that is gone (file edited by hand): back to the default
        }
    }

    private static void ReadValues(JsonObject values, LaunchOptions target, IReadOnlyList<string> models, JsonObject raw)
    {
        if (Choice(values[LaunchOptionDefs.Session], LaunchOptionDefs.SessionChoices) is { } session)
        {
            target.Session = session;
        }

        // a known level, or one an agent listed itself (Codex added "ultra") — not any word: Claude refuses "--effort turbo"
        if (AsString(values[LaunchOptionDefs.Effort]) is { } effort
            && (effort == "default" || Models.ModelCatalog.EffortSuffixes.Contains(effort) || ListedEffort(raw, effort)))
        {
            target.Effort = effort;
        }

        if (Choice(values[LaunchOptionDefs.Perm], LaunchOptionDefs.PermChoices) is { } perm)
        {
            target.Perm = perm;
        }

        // the alias list changes, so allow "default" + the current list + aliases not yet in the list (any string will do)
        if (AsString(values[LaunchOptionDefs.Model]) is { Length: > 0 } model)
        {
            target.Model = model == "default" || models.Contains(model) || IsPlausibleAlias(model) || Models.ModelCatalog.IsUsableName(model)
                ? model
                : "default";
        }

        if (AsBool(values[LaunchOptionDefs.Rc]) is { } rc)
        {
            target.Rc = rc;
        }
    }

    /// <summary>Whether it looks like a model alias (lowercase, digits, dots, hyphens, brackets). Keeps aliases saved before the list was refreshed.</summary>
    private static bool IsPlausibleAlias(string value)
        => value.Length <= 40 && value.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '-' or '[' or ']');

    /// <summary>
    /// Overwrites only known keys. Unknown keys are left untouched and thus preserved — inside the nested objects too: those used to be
    /// written anew, so running an older version once dropped what a newer one kept there (review 12-23).
    /// </summary>
    public static void Apply(IsleBarSettings s, JsonObject raw)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(raw);

        raw[KeyLang] = s.Lang;
        raw[KeyAgent] = s.Agent;
        raw[KeyFolder] = s.Folder;
        raw[KeyFiles] = s.Files;
        raw[KeyWebEngine] = s.WebEngine;
        raw[KeyModeOrder] = ToArray(s.ModeOrder);
        raw[KeyModesOff] = ToArray(s.ModesOff);
        raw[KeyNativeSearchBox] = s.NativeSearchBox;
        raw[KeyAudioBars] = s.AudioBars;
        raw[KeyPomoFocus] = s.PomodoroFocus;
        raw[KeyPomoBreak] = s.PomodoroBreak;
        raw[KeyPomoLong] = s.PomodoroLong;
        raw[KeyQuickTimers] = new JsonArray([.. s.QuickTimers.Select(m => (JsonNode)m)]);
        raw[KeyTimerDoneHold] = s.TimerDoneHold;
        raw[KeyModelsChecked] = s.ModelsChecked;
        raw[KeyQuick] = ToArray(s.Quick);
        raw[KeyHistory] = ToArray(s.History);
        raw[KeyModels] = ToArray(s.Models);
        raw[KeyCodexModels] = ToArray(s.CodexModels);
        raw[KeyRecentFolders] = ToArray(s.RecentFolders);
        SetValues(ObjectAt(raw, KeyValues), s.Values);
        SetValues(ObjectAt(raw, KeyCodexValues), s.CodexValues);
        var agentModels = AgentsAt(raw, KeyAgentModels, s.AgentModels.Keys);
        foreach (var (agent, list) in s.AgentModels)
        {
            agentModels[agent] = ToArray(list);
        }

        var agentEfforts = AgentsAt(raw, KeyAgentEfforts, s.AgentEfforts.Keys, AgentKind.Codex);
        foreach (var (agent, byModel) in s.AgentEfforts)
        {
            var models = new JsonObject();
            foreach (var (model, levels) in byModel)
            {
                models[model] = ToArray(levels);
            }

            agentEfforts[agent] = models;
        }

        var agentModelNames = AgentsAt(raw, KeyAgentModelNames, s.AgentModelNames.Keys);
        foreach (var (agent, byModel) in s.AgentModelNames)
        {
            var names = new JsonObject();
            foreach (var (model, name) in byModel)
            {
                names[model] = name;
            }

            agentModelNames[agent] = names;
        }

        var agentValues = AgentsAt(raw, KeyAgentValues, s.AgentValues.Keys);
        foreach (var (agent, values) in s.AgentValues)
        {
            SetValues(ObjectAt(agentValues, agent), values);
        }

        var customBefore = (raw[KeyCustomAgents] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
        raw[KeyCustomAgents] = new JsonArray([.. s.CustomAgents.Select(a =>
        {
            var item = customBefore.FirstOrDefault(o => AsString(o["id"]) == a.Id)?.DeepClone().AsObject() ?? [];
            item["id"] = a.Id;
            item["name"] = a.Name;
            item["command"] = a.Command;
            item["model_args"] = a.ModelArgs;
            item["models_command"] = a.ModelsCommand;
            return (JsonNode)item;
        })]);
        raw[KeyNotifyPower] = s.NotifyPower;
        raw[KeyNotifyBluetooth] = s.NotifyBluetooth;
        raw[KeyNotifyNetwork] = s.NotifyNetwork;
        raw[KeyNotifyFocus] = s.NotifyFocus;
        raw[KeyNotifyClipboard] = s.NotifyClipboard;
        raw[KeyNotifyLoad] = s.NotifyLoad;
        raw[KeyNotifyPrivacy] = s.NotifyPrivacy;
        raw[KeyNotifyToasts] = s.NotifyToasts;
        raw[KeyHideToastBanners] = s.HideToastBanners;
        raw[KeyCheckUpdates] = s.CheckUpdates;
        raw[KeyMuteChimeFullscreen] = s.MuteChimeFullscreen;
        raw[KeyCalendarIcs] = s.CalendarIcs;
        raw[KeyDropCommand] = s.DropCommand;
        raw[KeyStyleGlass] = s.StyleGlass;
        raw[KeyArrowAi] = s.ArrowAi;
        raw[KeyArrowShow] = s.ArrowShow;
        raw[KeyArrowTimers] = s.ArrowTimers;
        raw[KeyWheelModes] = s.WheelModes;
        raw[KeyRecentHover] = s.RecentHover;
        raw[KeyRecentClipboard] = s.RecentClipboard;
        raw[KeySearchApps] = s.SearchApps;
        raw[KeyBorderDone] = Ui.BorderColors.Normalize(s.BorderDone);
        raw[KeyBorderAsk] = Ui.BorderColors.Normalize(s.BorderAsk);
        raw[KeyBorderAlarm] = Ui.BorderColors.Normalize(s.BorderAlarm);
        raw[KeyBorderDrop] = Ui.BorderColors.Normalize(s.BorderDrop);
        raw.Remove("style_black");     // removed setting (09-30)
        raw.Remove("advanced");        // removed setting (10-01)
        raw.Remove("drop_transfer");   // removed setting (10-01, the attach/transfer toggle — behaviour now decided by whether drop_command is set)
        raw.Remove(KeyFlags);   // migrated, so remove it
    }

    /// <summary>
    /// Puts on <paramref name="raw"/> only what changed on <paramref name="s"/> since <paramref name="before"/>. For defaults that stood
    /// in for a file that couldn't be used: everything else in the file is the person's own and stays (review 12-25).
    /// False when nothing changed.
    /// </summary>
    public static bool ApplyChanges(IsleBarSettings s, IsleBarSettings before, JsonObject raw)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(raw);

        foreach (var agent in s.AgentValues.Keys)
        {
            before.ValuesFor(agent);   // an agent's options are created when first looked at: the defaults in them are not changes
        }

        var now = new JsonObject();
        var then = new JsonObject();
        Apply(s, now);
        Apply(before, then);
        if (JsonNode.DeepEquals(now, then))
        {
            return false;
        }

        // the lists that grow by themselves: what the file has and s never saw stays
        var file = FromJson(raw);
        foreach (var question in s.History)
        {
            file.History = QuestionHistory.Add(file.History, question);
        }

        foreach (var folder in s.RecentFolders.AsEnumerable().Reverse())
        {
            file.RecentFolders = RecentFolders.Add(file.RecentFolders, folder);
        }

        Apply(file, raw);
        now.Remove(KeyHistory);
        now.Remove(KeyRecentFolders);
        if (!JsonNode.DeepEquals(raw[KeyCustomAgents], then[KeyCustomAgents]))
        {
            now.Remove(KeyCustomAgents);   // the file has agents s never saw, under the same ids as new ones: those are kept
        }

        Overlay(now, then, raw);
        return true;
    }

    /// <summary>Copies to <paramref name="target"/> the values that differ between the two, inside nested objects one by one.</summary>
    private static void Overlay(JsonObject now, JsonObject then, JsonObject target)
    {
        foreach (var (key, value) in now)
        {
            if (JsonNode.DeepEquals(value, then[key]))
            {
                continue;
            }

            if (value is JsonObject inner && then[key] is JsonObject innerThen && target[key] is JsonObject innerTarget)
            {
                Overlay(inner, innerThen, innerTarget);
            }
            else
            {
                target[key] = value?.DeepClone();
            }
        }
    }

    private static void SetValues(JsonObject target, LaunchOptions v)
    {
        target[LaunchOptionDefs.Session] = v.Session;
        target[LaunchOptionDefs.Model] = v.Model;
        target[LaunchOptionDefs.Effort] = v.Effort;
        target[LaunchOptionDefs.Perm] = v.Perm;
        target[LaunchOptionDefs.Rc] = v.Rc;
    }

    /// <summary>The object under <paramref name="key"/> as it is, or a new one put there.</summary>
    private static JsonObject ObjectAt(JsonObject parent, string key)
    {
        if (parent[key] is not JsonObject obj)
        {
            obj = [];
            parent[key] = obj;
        }

        return obj;
    }

    /// <summary>
    /// The per-agent object under <paramref name="key"/>, without the agents that are gone: the ones the person added and removed, and
    /// those this version keeps there itself. An agent it doesn't know belongs to a newer version and stays.
    /// </summary>
    private static JsonObject AgentsAt(JsonObject raw, string key, IEnumerable<string> kept, string? alsoOurs = null)
    {
        var obj = ObjectAt(raw, key);
        foreach (var agent in obj.Select(p => p.Key).Except(kept).ToList())
        {
            if (AgentKind.IsCustom(agent) || agent == AgentKind.Antigravity || agent == alsoOurs)
            {
                obj.Remove(agent);
            }
        }

        return obj;
    }

    private static JsonArray ToArray(IEnumerable<string> items)
    {
        var arr = new JsonArray();
        foreach (var item in items)
        {
            arr.Add((JsonNode)item);
        }

        return arr;
    }

    private static List<string> StringList(JsonArray arr)
    {
        var list = new List<string>(arr.Count);
        foreach (var node in arr)
        {
            if (AsString(node) is { Length: > 0 } text)
            {
                list.Add(text);
            }
        }

        return list;
    }

    /// <summary>Whether a level appears in the effort lists the agents gave (<c>agent_efforts</c>).</summary>
    private static bool ListedEffort(JsonObject raw, string effort)
        => Models.ModelCatalog.IsEffortName(effort) && raw[KeyAgentEfforts] is JsonObject agents
           && agents.Select(a => a.Value).OfType<JsonObject>().SelectMany(m => m.Select(p => p.Value).OfType<JsonArray>())
               .Any(levels => StringList(levels).Contains(effort));

    private static string? Choice(JsonNode? node, IReadOnlyList<string> choices)
        => AsString(node) is { } text && choices.Contains(text) ? text : null;

    // ---- Return a value only when the type matches exactly. "true" (a string) or 1 is not a bool. ----

    private static string? AsString(JsonNode? node)
        => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static bool? AsBool(JsonNode? node)
        => node is JsonValue v && v.GetValueKind() == JsonValueKind.True ? true
            : node is JsonValue v2 && v2.GetValueKind() == JsonValueKind.False ? false
            : null;

    private static double? AsDouble(JsonNode? node)
        => node is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<double>(out var d) ? d : null;

    /// <summary>A whole number (an int written by this program, or one parsed from the file). Null for text, fractions or other types.</summary>
    private static int? AsWhole(JsonNode? node)
    {
        if (node is not JsonValue v || v.GetValueKind() != JsonValueKind.Number)
        {
            return null;
        }

        if (v.TryGetValue<int>(out var whole))
        {
            return whole;
        }

        return v.TryGetValue<double>(out var d) && d == Math.Floor(d) && d is >= int.MinValue and <= int.MaxValue ? (int)d : null;
    }

    /// <summary>Minute value (1–600). Null if not a number or out of range.</summary>
    private static int? Minutes(JsonNode? node)
    {
        try
        {
            var value = node?.GetValue<int>();
            return value is >= 1 and <= 600 ? value : null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}
