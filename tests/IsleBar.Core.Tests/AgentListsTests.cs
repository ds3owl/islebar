using System.Text.Json.Nodes;
using IsleBar.Cli;
using IsleBar.Core.Configuration;
using IsleBar.Core.Island;
using IsleBar.Core.Launch;
using IsleBar.Core.Localization;
using IsleBar.Core.Models;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>
/// User 12-02: models come from the agents themselves (codex debug models, agy models, an added agent's list command), Antigravity
/// (Gemini) is an agent, any model can be typed, and people can add their own AI command lines.
/// </summary>
public class AgentListsTests
{
    // ---------- model lists ----------

    // the shape of `codex debug models` (codex-cli 0.165.0, PC 12-02), cut down
    private const string CodexCatalog = """
        {"models":[
          {"slug":"gpt-6.1-terra","display_name":"GPT-6.1 Terra","visibility":"list","priority":1},
          {"slug":"gpt-reserve","display_name":"GPT-Reserve","visibility":"hide","priority":2,"supported_reasoning_levels":[{"effort":"low"}]},
          {"slug":"gpt-6-sol","display_name":"GPT-6-Sol","visibility":"list","priority":5,"supported_reasoning_levels":[{"effort":"low"},{"effort":"medium"},{"effort":"high"},{"effort":"xhigh"},{"effort":"max"},{"effort":"ultra"}]},
          {"slug":"gpt-6.1-sol","display_name":"GPT-6.1-Sol","visibility":"list","priority":3,"supported_reasoning_levels":[{"effort":"low"},{"effort":"medium"},{"effort":"high"},{"effort":"xhigh"},{"effort":"max"}]},
          {"slug":"codex-auto-review","visibility":"hide","priority":10}
        ]}
        """;

    [Fact]
    public void Codex_catalog_gives_the_listed_models_in_its_own_order()
        => Assert.Equal(["gpt-6.1-terra", "gpt-6.1-sol", "gpt-6-sol"], ModelCatalog.ParseCodex(CodexCatalog));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"models":"x"}""")]
    [InlineData("""[1,2]""")]
    public void Unreadable_codex_output_gives_nothing(string? json) => Assert.Empty(ModelCatalog.ParseCodex(json));

    [Fact]
    public void Agy_lines_give_the_ids_and_skip_headings_and_progress()
    {
        // `agy models` on PC 12-02 (free account), with the progress line agy prints and a heading another tool might print
        const string output = "Fetching available models...\nAvailable models:\n"
                              + "gemini-4-hydrogen-high\tGemini 4 Hydrogen (High)\n"
                              + "gemini-4-hydrogen-xhigh\tGemini 4 Hydrogen (XHigh)\r\n"
                              + "\n  gemini-4-hydrogen-medium   Gemini 4 Hydrogen (Medium)\n"
                              + "gemini-4-hydrogen-low\tGemini 4 Hydrogen (Low)\n"
                              + "gemini-4-hydrogen-low\tagain\n";
        Assert.Equal(["gemini-4-hydrogen-high", "gemini-4-hydrogen-xhigh", "gemini-4-hydrogen-medium", "gemini-4-hydrogen-low"],
            ModelCatalog.ParseLines(output));
    }

    [Fact]
    public void Header_and_note_lines_are_not_models()
        => Assert.Equal(["llama3:8b", "qwen3"], ModelCatalog.ParseLines("NAME  ID  SIZE\nllama3:8b  a1b2  4 GB\nNote: pull more\nqwen3  c3  2 GB"));

    [Fact]
    public void Only_variant_groups_fold_and_models_without_variants_get_no_effort()
    {
        string[] ids = ["gemini-4-ultra", "gemini-4-hydrogen-low", "gemini-4-hydrogen-high", "gemini-4-flash"];
        Assert.Equal(["gemini-4-ultra", "gemini-4-hydrogen", "gemini-4-flash"], ModelCatalog.Families(ids));
        var efforts = ModelCatalog.FamilyEfforts(ids);
        Assert.Null(ModelCatalog.EffortToSend(efforts, "gemini-4-flash", "high"));
        Assert.Equal("high", ModelCatalog.EffortToSend(efforts, "default", "max"));   // the flash and ultra lists don't narrow it
        Assert.Equal(["low", "high"], ModelCatalog.EffortChoices(efforts));
        Assert.Empty(ModelCatalog.EffortChoices(Agy("gemini-4-flash")));   // known, none has levels: only "default"
        Assert.Null(ModelCatalog.EffortToSend(Agy("gemini-4-flash"), null, "high"));
        var args = AntigravityProfile.Instance.BuildArgs("agy.exe", null, new LaunchOptions { Perm = "bypass", Model = "gemini-4-flash", Effort = "high" }, efforts);
        Assert.DoesNotContain("--effort", args);
    }

    [Fact]
    public void Bulleted_lists_give_their_ids()
        => Assert.Equal(["gpt-x", "big-1"], ModelCatalog.ParseLines("Models:\n- gpt-x (fast)\n* big-1\n-rf"));

    [Fact]
    public void A_runaway_list_is_cut()
        => Assert.Equal(ModelCatalog.MaxModels, ModelCatalog.ParseLines(string.Join('\n', Enumerable.Range(0, 500).Select(i => $"m{i}"))).Count);

    [Fact]
    public void Effort_variants_fold_into_one_button_per_model()
    {
        IReadOnlyList<string> ids = ["gemini-4-neon-high", "gemini-4-hydrogen-high", "gemini-4-hydrogen-low", "gemini-4-neon-low", "gpt-6-sol"];
        Assert.Equal(["gemini-4-neon", "gemini-4-hydrogen", "gpt-6-sol"], ModelCatalog.Families(ids));
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Agy(params string[] ids) => ModelCatalog.FamilyEfforts(ids);

    [Theory]
    [InlineData("high", "high")]
    [InlineData("max", "xhigh")]      // Hydrogen has no "max": the nearest lighter one it has
    [InlineData("medium", "medium")]
    [InlineData("minimal", "low")]    // nothing lighter: its lightest
    [InlineData("default", null)]
    public void Effort_is_one_the_model_has(string chosen, string? passed)
    {
        var efforts = Agy("gemini-4-hydrogen-high", "gemini-4-hydrogen-xhigh", "gemini-4-hydrogen-medium", "gemini-4-hydrogen-low");
        Assert.Equal(passed, ModelCatalog.EffortToSend(efforts, "gemini-4-hydrogen", chosen));
    }

    [Fact]
    public void With_no_model_chosen_the_effort_is_one_every_model_has()
    {
        var efforts = Agy("gemini-4-hydrogen-low", "gemini-4-hydrogen-xhigh", "gemini-4-neon-low", "gemini-4-neon-high", "gemini-4-neon-xhigh");
        Assert.Equal("xhigh", ModelCatalog.EffortToSend(efforts, "default", "max"));
        Assert.Equal("low", ModelCatalog.EffortToSend(efforts, null, "high"));     // Hydrogen has no "high" here
        Assert.Equal("max", ModelCatalog.EffortToSend(ModelCatalog.NoEfforts, null, "max"));   // nothing known: as chosen
        var args = AntigravityProfile.Instance.BuildArgs("agy.exe", null, new LaunchOptions { Perm = "bypass", Effort = "max" },
            Agy("gemini-4-hydrogen-low", "gemini-4-hydrogen-high", "gemini-4-hydrogen-xhigh"));
        Assert.Equal(["agy.exe", "--dangerously-skip-permissions", "--effort", "xhigh"], args);
    }

    [Fact]
    public void Effort_for_a_model_without_known_levels_is_one_every_listed_model_has()
    {
        var efforts = Agy("gemini-4-hydrogen-low", "gemini-4-hydrogen-high", "gemini-4-neon-low", "gemini-4-neon-high");
        Assert.Equal("high", ModelCatalog.EffortToSend(efforts, "gemini-5-argon", "max"));   // typed: no "max" it might refuse
        Assert.Equal("max", ModelCatalog.EffortToSend(ModelCatalog.NoEfforts, "gemini-5-argon", "max"));   // nothing known: as chosen
    }

    [Fact]
    public void The_effort_list_is_every_level_the_agents_models_have()
    {
        Assert.Equal(["low", "medium", "high", "xhigh", "max", "ultra"], ModelCatalog.EffortChoices(ModelCatalog.ParseCodexEfforts(CodexCatalog)));
        Assert.Equal(["low", "high"], ModelCatalog.EffortChoices(Agy("m-high", "m-low")));
        Assert.Equal(ModelCatalog.DefaultEfforts, ModelCatalog.EffortChoices(ModelCatalog.NoEfforts));   // Claude, or not asked yet
        Assert.Equal(["low", "medium", "high", "xhigh", "max"], new IsleBarSettings().EffortChoicesFor(AgentKind.Claude));
    }

    // ---------- Codex effort (12-02: it has one — `-c model_reasoning_effort=…`) ----------

    [Fact]
    public void Codex_catalog_gives_each_models_effort_levels()
    {
        var efforts = ModelCatalog.ParseCodexEfforts(CodexCatalog);
        Assert.Equal(["low", "medium", "high", "xhigh", "max", "ultra"], efforts["gpt-6-sol"]);
        Assert.Equal(["low", "medium", "high", "xhigh", "max"], efforts["gpt-6.1-sol"]);
        Assert.False(efforts.ContainsKey("gpt-reserve"));   // hidden models too
        Assert.False(efforts.ContainsKey("gpt-6.1-terra"));  // it listed none
        Assert.Same(ModelCatalog.NoEfforts, ((IAgentProfile)ClaudeProfile.Instance).ParseEfforts("x"));
    }

    [Fact]
    public void Codex_effort_goes_in_as_a_config_override_and_only_a_level_the_model_has()
    {
        Assert.True(CodexProfile.Instance.Supports(LaunchOptionDefs.Effort));
        var efforts = ModelCatalog.ParseCodexEfforts(CodexCatalog);
        var args = CodexProfile.Instance.BuildArgs("codex.cmd", "fix it", new LaunchOptions { Perm = "bypass", Model = "gpt-6.1-sol", Effort = "ultra" }, efforts);
        Assert.Equal(["codex.cmd", "--dangerously-bypass-approvals-and-sandbox", "-m", "gpt-6.1-sol", "-c", "model_reasoning_effort=max", "fix it"], args);
        var resume = CodexProfile.Instance.BuildArgs("codex.cmd", null, new LaunchOptions { Session = "resume", Perm = "ask", Effort = "high" }, efforts);
        Assert.Equal(["codex.cmd", "resume", "-c", "model_reasoning_effort=high"], resume);
        var plain = CodexProfile.Instance.BuildArgs("codex.cmd", null, new LaunchOptions { Perm = "ask" });
        Assert.Equal(["codex.cmd"], plain);   // "default" effort: nothing
    }

    [Theory]
    [InlineData("gemini-4-neon", true)]
    [InlineData("Gemini 4 Hydrogen (Low)", true)]   // agy takes the shown name too (PC 12-02)
    [InlineData("anthropic/claude-opus-5-5", true)]
    [InlineData("-rf", false)]
    [InlineData(" padded", false)]
    [InlineData("two\nlines", false)]
    [InlineData("", false)]
    public void Typed_model_names_are_checked(string name, bool usable) => Assert.Equal(usable, ModelCatalog.IsUsableName(name));

    // ---------- Antigravity ----------

    [Fact]
    public void Antigravity_question_model_and_effort()
    {
        var values = new LaunchOptions { Perm = "auto", Model = "gemini-4-hydrogen", Effort = "max" };
        var args = AntigravityProfile.Instance.BuildArgs("agy.exe", "Fix the bug", values, Agy("gemini-4-hydrogen-low", "gemini-4-hydrogen-high"));
        Assert.Equal(["agy.exe", "--mode", "auto", "--model", "gemini-4-hydrogen", "--effort", "high", "-i", "Fix the bug"], args);
    }

    [Theory]
    [InlineData("bypass", new[] { "--dangerously-skip-permissions" })]
    [InlineData("plan", new[] { "--mode", "plan" })]
    [InlineData("ask", new[] { "--settings", "{\"agentMode\":\"\",\"toolPermission\":\"strict\"}" })]   // agy starts in "auto" by itself — "ask" must say so, and strict or files are written unasked
    public void Antigravity_permissions(string perm, string[] expected)
    {
        var args = AntigravityProfile.Instance.BuildArgs("agy.exe", null, new LaunchOptions { Perm = perm });
        Assert.Equal(["agy.exe", .. expected], args);
    }

    [Fact]
    public void Antigravity_continue_resume_and_remote_control()
    {
        var cont = AntigravityProfile.Instance.BuildArgs("agy.exe", "go on", new LaunchOptions { Session = "continue", Perm = "bypass", Rc = true });
        Assert.Equal(["agy.exe", "-c", "--dangerously-skip-permissions", "--remote-control", "-i", "go on"], cont);
        // no "pick" for agy: "-i /resume" was a question to the model, not its command (PC 12-02) — one chosen before runs as new
        var resume = AntigravityProfile.Instance.BuildArgs("agy.exe", "hi", new LaunchOptions { Session = "resume", Perm = "bypass" });
        Assert.Equal(["agy.exe", "--dangerously-skip-permissions", "-i", "hi"], resume);
        Assert.Equal(["new", "continue"], LaunchOptionDefs.SessionChoicesFor(AgentKind.Antigravity));
        Assert.Equal(["new", "continue", "resume"], LaunchOptionDefs.SessionChoicesFor(AgentKind.Codex));
    }

    [Fact]
    public void Antigravity_full_id_takes_no_extra_effort_and_dash_questions_stay_questions()
    {
        var args = AntigravityProfile.Instance.BuildArgs("agy.exe", "-v why", new LaunchOptions { Perm = "bypass", Model = "gemini-4-hydrogen-low", Effort = "high" });
        Assert.Equal(["agy.exe", "--dangerously-skip-permissions", "--model", "gemini-4-hydrogen-low", "-i", " -v why"], args);
    }

    [Fact]
    public void Antigravity_lists_its_models_itself()
    {
        Assert.Equal(["models"], AntigravityProfile.Instance.ModelListArgs);
        Assert.Equal(["debug", "models"], CodexProfile.Instance.ModelListArgs);
        Assert.Null(((IAgentProfile)ClaudeProfile.Instance).ModelListArgs);   // Claude: aliases from the docs
    }

    // recorded on PC 12-02 (agy 1.5.21), paths shortened
    private const string PreInvocation = """{"conversationId":"7865c3b8-9252-4924-b177-0ed3e507d91b","cwd":"C:\\p\\agy_test","hookEventName":"PreInvocation","initialNumSteps":1,"invocationNum":0,"lastUserInput":"Reply with the single word OK.","modelName":"gemini-4-hydrogen-low"}""";
    private const string Stop = """{"continuationActive":false,"conversationId":"7865c3b8-9252-4924-b177-0ed3e507d91b","cwd":"C:\\p\\agy_test","error":"","executionNum":0,"fullyIdle":true,"hookEventName":"Stop","lastUserInput":"Reply with the single word OK.","terminationReason":"NO_TOOL_CALL"}""";

    [Fact]
    public void Antigravity_hook_lights_working_then_done_and_answers_its_stop_hook()
    {
        using var dir = new TempDir();
        var (code, said) = Hook(PreInvocation, dir.Path);
        Assert.Equal((0, "{}"), (code, said.Trim()));
        var working = Assert.Single(new ActivityStore(dir.Path).Read(DateTimeOffset.UtcNow));
        Assert.Equal(ActivityKind.AgentWorking, working.Kind);
        Assert.Equal("Antigravity", working.AgentLabel);
        Assert.Equal("Reply with the single word OK.", working.Name);

        (code, said) = Hook(Stop, dir.Path);
        Assert.Equal((0, """{"decision":"allow"}"""), (code, said.Trim()));
        var done = Assert.Single(new ActivityStore(dir.Path).Read(DateTimeOffset.UtcNow));
        Assert.Equal(ActivityKind.AgentDone, done.Kind);
        Assert.Equal("Reply with the single word OK.", done.Name);   // the prompt name carries over
    }

    [Fact]
    public void Antigravity_done_is_named_by_its_prompt_even_without_a_folder()
    {
        // an untrusted folder: agy sends an empty cwd, and the working state may be gone (PC 12-02)
        using var dir = new TempDir();
        var noFolder = Stop.Replace("\"cwd\":\"C:\\\\p\\\\agy_test\"", "\"cwd\":\"\"");
        Assert.Contains("\"cwd\":\"\"", noFolder);
        Hook(noFolder, dir.Path);
        Assert.Equal("Reply with the single word OK.", Assert.Single(new ActivityStore(dir.Path).Read(DateTimeOffset.UtcNow)).Name);
    }

    [Fact]
    public void Antigravity_later_invocations_and_unknown_events_change_nothing()
    {
        Assert.Null(AgentHook.FromAntigravityHook(PreInvocation.Replace("\"invocationNum\":0", "\"invocationNum\":3")));
        Assert.Null(AgentHook.FromAntigravityHook("""{"hookEventName":"PostToolUse","conversationId":"x"}"""));
        Assert.Null(AgentHook.FromAntigravityHook("nonsense"));
    }

    [Fact]
    public void Antigravity_cancel_clears_and_errors_turn_red()
    {
        var cancel = AgentHook.FromAntigravityHook(Stop.Replace("NO_TOOL_CALL", "USER_CANCELED"))!;
        Assert.Null(cancel.Write);
        Assert.Equal(ActivityKind.AgentWorking, cancel.OnlyOver);

        var quota = AgentHook.FromAntigravityHook(Stop.Replace("NO_TOOL_CALL", "ERROR").Replace("\"error\":\"\"", "\"error\":\"429 RESOURCE_EXHAUSTED\""))!;
        Assert.Equal("error", quota.Write!.State);
        Assert.Contains("Antigravity", quota.Write.Title);

        var other = AgentHook.FromAntigravityHook(Stop.Replace("NO_TOOL_CALL", "ERROR").Replace("\"error\":\"\"", "\"error\":\"boom\""))!;
        Assert.Equal("error", other.Write!.State);
        var port = AgentHook.FromAntigravityHook(Stop.Replace("NO_TOOL_CALL", "ERROR").Replace("\"error\":\"\"", "\"error\":\"connect 127.0.0.1:14290 refused\""))!;
        Assert.Equal(other.Write.Title, port.Write!.Title);   // a stop, not the usage limit
    }

    [Fact]
    public void Only_antigravity_hooks_get_a_reply()
    {
        Assert.Null(AgentHook.Reply(AgentKind.Claude, Stop));
        Assert.Null(AgentHook.Reply(AgentKind.Codex, Stop));
        Assert.Equal("{}", AgentHook.Reply(AgentKind.Antigravity, "garbage"));   // a reply even when the input was unreadable
    }

    private static (int Code, string Out) Hook(string stdin, string dir)
    {
        var output = new StringWriter();
        var code = CommandRunner.Run(["hook", "--agent", "antigravity", "--dir", dir], output, new StringWriter(), new StringReader(stdin));
        return (code, output.ToString());
    }

    [Fact]
    public void Antigravity_folder_trust_adds_to_its_list_and_keeps_the_rest()
    {
        using var dir = new TempDir();
        var file = dir.File("settings.json");
        File.WriteAllText(file, """{"theme":"dark","trustedWorkspaces":["C:\\other"]}""");
        Assert.True(FolderTrust.EnsureAntigravity(file, @"C:\Users\me\ClaudeBar\"));
        Assert.False(FolderTrust.EnsureAntigravity(file, @"c:\users\me\claudebar"));   // already there (case and trailing \ aside)
        var root = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        Assert.Equal("dark", (string?)root["theme"]);
        Assert.Equal([@"C:\other", @"C:\Users\me\ClaudeBar"], root["trustedWorkspaces"]!.AsArray().Select(n => (string?)n));
    }

    [Fact]
    public void Antigravity_folder_trust_never_creates_the_file()
    {
        using var dir = new TempDir();
        Assert.False(FolderTrust.EnsureAntigravity(dir.File("missing.json"), @"C:\x"));
        Assert.False(File.Exists(dir.File("missing.json")));
    }

    // ---------- agents the person added ----------

    private static CustomAgent OpenCode(string command = "opencode run {prompt}", string modelArgs = "--model {model}") => new()
    {
        Id = "custom-1",
        Name = "OpenCode",
        Command = command,
        ModelArgs = modelArgs,
    };

    [Fact]
    public void Added_agent_puts_the_question_where_prompt_is()
    {
        var profile = new CustomAgentProfile(OpenCode());
        Assert.Equal(["C:\\bin\\opencode.exe", "run", "Fix it", "--model", "big-1"],
            profile.BuildArgs("C:\\bin\\opencode.exe", "Fix it", new LaunchOptions { Model = "big-1" }));
        Assert.Equal(["opencode.exe", "run"], profile.BuildArgs("opencode.exe", "", new LaunchOptions()));   // no question: the token goes
    }

    [Fact]
    public void Added_agent_without_prompt_token_gets_the_question_last()
    {
        var profile = new CustomAgentProfile(OpenCode("aider --yes", "--model"));
        Assert.Equal(["aider.exe", "--yes", "--model", "gpt-x", "Fix it"], profile.BuildArgs("aider.exe", "Fix it", new LaunchOptions { Model = "gpt-x" }));
    }

    [Fact]
    public void Added_agent_inline_prompt_and_no_model_option()
    {
        var profile = new CustomAgentProfile(OpenCode("tool --message={prompt} --fast", ""));
        Assert.False(profile.Supports(LaunchOptionDefs.Model));
        Assert.False(profile.Supports(LaunchOptionDefs.Perm));
        Assert.Equal(["tool.exe", "--message=hi there", "--fast"], profile.BuildArgs("tool.exe", "hi there", new LaunchOptions { Model = "ignored" }));
        Assert.Equal(["tool.exe", "--fast"], profile.BuildArgs("tool.exe", null, new LaunchOptions()));
        var aider = new CustomAgentProfile(OpenCode("aider --message {prompt}", "--model {model}"));
        Assert.Equal(["aider.exe", "--model", "gpt-x"], aider.BuildArgs("aider.exe", "", new LaunchOptions { Model = "gpt-x" }));
    }

    [Fact]
    public void Added_agent_program_is_looked_up_like_the_others()
    {
        Assert.Equal(["opencode.exe", "opencode.cmd", "opencode.bat", "opencode"], new CustomAgentProfile(OpenCode()).WindowsFileNames);
        var quoted = new CustomAgentProfile(OpenCode("\"C:\\Program Files\\Tool\\tool.exe\" {prompt}"));
        Assert.Equal(["C:\\Program Files\\Tool\\tool.exe"], quoted.WindowsFileNames);
    }

    [Fact]
    public void Commands_split_on_spaces_and_group_quotes()
    {
        Assert.Equal(["C:\\Program Files\\x\\x.exe", "run", "{prompt}"], CommandLine.Split("\"C:\\Program Files\\x\\x.exe\"  run {prompt}"));
        Assert.Equal(["a", ""], CommandLine.Split("a \"\""));
        Assert.Empty(CommandLine.Split("   "));
        // Windows rules: \" is a quote inside the argument, backslashes elsewhere stay (review 12-02)
        Assert.Equal(["tool.exe", "--config", "{\"mode\":\"plan\"}", "{prompt}"],
            CommandLine.Split("tool.exe --config \"{\\\"mode\\\":\\\"plan\\\"}\" {prompt}"));
        Assert.Equal(["C:\\a\\b", "x\\\\y"], CommandLine.Split("C:\\a\\b x\\\\y"));
        Assert.Equal(["a\\", "b"], CommandLine.Split("\"a\\\\\" b"));
    }

    [Fact]
    public void Agent_kinds_names_and_placeholders()
    {
        Assert.True(AgentKind.IsSetting(AgentKind.Antigravity));
        Assert.True(AgentKind.IsSetting("custom-3"));
        Assert.False(AgentKind.IsSetting("custom-"));
        Assert.False(AgentKind.IsSetting("custom-../x"));
        Assert.Equal("Antigravity", AgentKind.Label("antigravity"));
        Assert.Equal("OpenCode", AgentKind.Label("OpenCode"));   // pushed by another tool
        Assert.Equal("Claude", AgentKind.Label(null));
        Assert.Equal("Ask Antigravity", Placeholders.For(BarMode.Claude, AgentKind.Antigravity));
        Assert.Equal("Ask OpenCode", Placeholders.For(BarMode.Claude, "custom-1", "OpenCode"));
    }

    [Fact]
    public void Push_takes_an_added_agents_name()
    {
        using var dir = new TempDir();
        var code = CommandRunner.Run(["push", "--kind", "agent-done", "--state", "done", "--agent", "OpenCode", "--id", "custom-1", "--dir", dir.Path],
            new StringWriter(), new StringWriter());
        Assert.Equal(0, code);
        Assert.Equal("OpenCode", Assert.Single(new ActivityStore(dir.Path).Read(DateTimeOffset.UtcNow)).AgentLabel);
        Assert.Equal(2, CommandRunner.Run(["push", "--agent", new string('x', 30), "--dir", dir.Path], new StringWriter(), new StringWriter()));
    }

    // ---------- settings ----------

    [Fact]
    public void Added_agents_lists_and_options_survive_a_save()
    {
        var s = new IsleBarSettings { Agent = "custom-1" };
        s.CustomAgents.Add(OpenCode());
        s.SetRawModels(AgentKind.Antigravity, ["gemini-4-hydrogen-low", "gemini-4-hydrogen-high"]);
        s.SetRawModels("custom-1", ["big-1", "small-1"]);
        s.ValuesFor(AgentKind.Antigravity).Model = "gemini-4-hydrogen";
        s.ValuesFor(AgentKind.Antigravity).Effort = "high";
        s.ValuesFor("custom-1").Model = "Typed Model 7";
        s.SetRawModels(AgentKind.Codex, ["gpt-6.1-sol"]);
        s.SetEfforts(AgentKind.Codex, new Dictionary<string, IReadOnlyList<string>> { ["gpt-6.1-sol"] = ["low", "ultra"] });
        s.ValuesFor(AgentKind.Codex).Effort = "ultra";

        var raw = new JsonObject();
        SettingsCodec.Apply(s, raw);
        var back = SettingsCodec.FromJson(JsonNode.Parse(raw.ToJsonString())!.AsObject());

        Assert.Equal("custom-1", back.Agent);
        var agent = Assert.Single(back.CustomAgents);
        Assert.Equal(("OpenCode", "opencode run {prompt}", "--model {model}"), (agent.Name, agent.Command, agent.ModelArgs));
        Assert.Equal(["gemini-4-hydrogen"], back.ModelsFor(AgentKind.Antigravity));   // one button per model
        Assert.Equal(["gemini-4-hydrogen-low", "gemini-4-hydrogen-high"], back.RawModelsFor(AgentKind.Antigravity));
        Assert.Equal("gemini-4-hydrogen", back.ValuesFor(AgentKind.Antigravity).Model);
        Assert.Equal("high", back.ValuesFor(AgentKind.Antigravity).Effort);
        Assert.Equal("Typed Model 7", back.ValuesFor("custom-1").Model);
        Assert.Equal(["gpt-6.1-sol"], back.ModelsFor(AgentKind.Codex));
        Assert.Equal(["low", "ultra"], back.EffortLevelsFor(AgentKind.Codex)["gpt-6.1-sol"]);
        Assert.Equal("ultra", back.ValuesFor(AgentKind.Codex).Effort);   // a level beyond the five labelled ones survives
        Assert.Equal(["low", "high"], back.EffortChoicesFor(AgentKind.Antigravity));
    }

    [Fact]
    public void A_missing_added_agent_falls_back_to_claude()
    {
        var raw = JsonNode.Parse("""{"agent":"custom-9","custom_agents":[{"id":"custom-1","name":"A","command":"a"}],"agent_models":{"custom-9":["x"],"claude":["y"]}}""")!.AsObject();
        var s = SettingsCodec.FromJson(raw);
        Assert.Equal(AgentKind.Claude, s.Agent);
        Assert.False(s.AgentModels.ContainsKey("custom-9"));   // lists only for agents that exist
        Assert.False(s.AgentModels.ContainsKey("claude"));
    }

    [Fact]
    public void Clone_copies_the_new_parts()
    {
        var s = new IsleBarSettings();
        s.CustomAgents.Add(OpenCode());
        s.SetRawModels(AgentKind.Antigravity, ["m-low"]);
        s.ValuesFor(AgentKind.Antigravity).Model = "m";
        var copy = s.Clone();
        copy.CustomAgents[0].Name = "changed";
        copy.ValuesFor(AgentKind.Antigravity).Model = "n";
        copy.AgentModels[AgentKind.Antigravity].Add("m-high");
        Assert.Equal("OpenCode", s.CustomAgents[0].Name);
        Assert.Equal("m", s.ValuesFor(AgentKind.Antigravity).Model);
        Assert.Equal(["m-low"], s.RawModelsFor(AgentKind.Antigravity));
    }

    [Fact]
    public void Profiles_for_added_agents_come_from_the_settings()
    {
        var s = new IsleBarSettings();
        s.CustomAgents.Add(OpenCode());
        Assert.IsType<CustomAgentProfile>(AgentProfiles.Get("custom-1", s));
        Assert.Same(ClaudeProfile.Instance, AgentProfiles.Get("custom-2", s));   // gone: Claude, as with any unknown name
        Assert.Equal("OpenCode", AgentProfiles.LabelOf("custom-1", s));
        Assert.Equal("Antigravity", AgentProfiles.LabelOf(AgentKind.Antigravity, s));
        s.CustomAgents.Add(new CustomAgent { Id = "custom-5" });
        Assert.Equal("AI", AgentProfiles.LabelOf("custom-5", s));   // no name yet: as in its notify command
        Assert.Equal("custom-2", CustomAgent.NextId(s.CustomAgents));
    }
}
