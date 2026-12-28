using IsleBar.Core.Configuration;
using IsleBar.Core.Models;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>Newest of each model name in front, older versions behind (user 12-08), and Claude's list from its own catalog.</summary>
public sealed class ModelLineupTests
{
    // ---------------- Newest and older ----------------

    [Fact]
    public void Claude_aliases_are_the_newest_and_full_ids_of_the_same_name_are_older()
    {
        // the stored list after the catalog merge: the four aliases first, then the catalog's other ids in its order (PC 12-08)
        var (newest, older) = ModelLineup.Split(
        [
            "opus", "sonnet", "haiku", "fable", "claude-fable-5-1", "claude-haiku-4-5-20251001", "claude-sonnet-5", "claude-opus-5",
            "claude-fable-5", "claude-opus-4-8", "claude-opus-4-7", "claude-opus-4-6", "claude-sonnet-4-6", "claude-mythos-5-2",
            "claude-mythos-5-1",
        ]);

        Assert.Equal(["opus", "sonnet", "haiku", "fable", "claude-mythos-5-2"], newest);
        Assert.Equal(10, older.Count);
        Assert.Contains("claude-mythos-5-1", older);
        Assert.Contains("claude-haiku-4-5-20251001", older);
    }

    [Fact]
    public void Codex_keeps_the_highest_version_of_each_name_in_its_own_order()
    {
        var (newest, older) = ModelLineup.Split(["gpt-6.1-terra", "gpt-6.1-sol", "gpt-6-astra", "gpt-6-sol", "gpt-6-luna", "gpt-5.6-luna"]);

        Assert.Equal(["gpt-6.1-terra", "gpt-6.1-sol", "gpt-6-astra", "gpt-6-luna"], newest);
        Assert.Equal(["gpt-6-sol", "gpt-5.6-luna"], older);
    }

    [Fact]
    public void Version_parts_compare_as_numbers_not_text()
    {
        var (newest, older) = ModelLineup.Split(["gpt-6.9-sol", "gpt-6.10-sol", "claude-opus-4-10", "claude-opus-4-9"]);

        Assert.Equal(["gpt-6.10-sol", "claude-opus-4-10"], newest);
        Assert.Equal(["gpt-6.9-sol", "claude-opus-4-9"], older);
    }

    [Fact]
    public void Ids_without_a_version_are_never_put_away()
    {
        // Antigravity after its effort variants are folded (PC 12-08)
        string[] ids =
        [
            "gemini-4-neon", "gemini-4-carbon", "gemini-4-hydrogen", "gemini-pro-orchestrator-neon", "gemini-pro-orchestrator",
            "gemini-pro-orchestrator-argon", "claude-opus-5-5", "claude-sonnet-5-5",
        ];

        var (newest, older) = ModelLineup.Split(ids);

        Assert.Equal(ids, newest);
        Assert.Empty(older);
    }

    [Fact]
    public void An_older_gemini_goes_behind_the_newer_one_of_its_name()
    {
        var (newest, older) = ModelLineup.Split(["gemini-3.5-neon", "gemini-4-neon", "gemini-4-carbon"]);

        Assert.Equal(["gemini-4-neon", "gemini-4-carbon"], newest);
        Assert.Equal(["gemini-3.5-neon"], older);
    }

    [Fact]
    public void A_gpt_without_a_name_is_its_own_line()
    {
        var (newest, older) = ModelLineup.Split(["gpt-6.1-sol", "gpt-5.5", "gpt-5.4", "gpt-6-sol"]);

        Assert.Equal(["gpt-6.1-sol", "gpt-5.5"], newest);
        Assert.Equal(["gpt-5.4", "gpt-6-sol"], older);
    }

    [Theory]
    // Claude
    [InlineData("opus", false, false, "Opus")]
    [InlineData("claude-mythos-5-2", false, false, "Mythos")]
    [InlineData("claude-mythos-5-1", true, false, "Mythos 5.1")]
    [InlineData("claude-opus-5", true, false, "Opus 5")]
    [InlineData("claude-haiku-4-5-20251001", true, false, "Haiku 4.5")]
    // Codex
    [InlineData("gpt-6.1-sol", false, false, "Sol")]
    [InlineData("gpt-6-sol", true, false, "Sol 6")]
    [InlineData("gpt-5.6-luna", true, false, "Luna 5.6")]
    [InlineData("gpt-6.1-codex-max", false, false, "Codex Max")]
    [InlineData("gpt-5.5", false, false, "GPT-5.5")]
    [InlineData("gpt-5.4", true, false, "GPT-5.4")]
    // Antigravity: the maker in front
    [InlineData("gemini-4-neon", false, true, "Gemini Neon")]
    [InlineData("gemini-3.5-neon", true, true, "Gemini Neon 3.5")]
    [InlineData("claude-opus-5-5", false, true, "Claude Opus")]
    public void Labels_follow_one_rule(string id, bool older, bool withMaker, string expected)
        => Assert.Equal(expected, ModelLineup.Label(id, older, withMaker));

    [Theory]
    [InlineData("gemini-pro-orchestrator")]
    [InlineData("opus[1m]")]
    [InlineData("llama3.1:8b")]
    public void Ids_outside_the_patterns_get_no_label(string id) => Assert.Null(ModelLineup.Label(id, false, true));

    // ---------------- Claude's catalog ----------------

    /// <summary>Hand-written in the shape of Claude Code's model-catalog file (version 2, PC 12-08), trimmed to what is read.</summary>
    private const string Catalog = """
        {"version":2,"fetchedAt":1,"staleAt":2,"catalog":{"surface":"cc","config":{"id":"cc","models":[
          {"id":"claude-opus-5-5","short_name":"Opus","section":"main"},
          {"id":"claude-fable-5-2","short_name":"Fable","section":"main"},
          {"id":"claude-sonnet-5-5","section":"main"},
          {"id":"claude-haiku-5-5","section":"main"},
          {"id":"claude-opus-4-8","section":"overflow"},
          {"id":"claude-mythos-5-2","short_name":"Mythos","section":"overflow"},
          {"id":"something-else","section":"overflow"}
        ],"provider_alias_targets":{
          "fable":{"default":"claude-fable-5-2"},
          "haiku":{"default":"claude-haiku-5-5"},
          "opus":{"default":"claude-opus-5-5","per_provider":{"vertex":"claude-opus-5-5"}},
          "sonnet":{"default":"claude-sonnet-5-5"}
        }}}}
        """;

    [Fact]
    public void Catalog_gives_aliases_for_their_models_and_ids_for_the_rest()
        => Assert.Equal(["opus", "fable", "sonnet", "haiku", "claude-opus-4-8", "claude-mythos-5-2"], ClaudeModelCache.Parse(Catalog));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"catalog":{"config":{}}}""")]
    [InlineData("""{"catalog":{"config":{"models":[{"id":"claude-opus-5-5"},{"id":"claude-fable-5-2"}]}}}""")]
    // another shape than the one we know threw instead, and the docs were never asked (review 12-25)
    [InlineData("""{"catalog":"moved"}""")]
    [InlineData("""{"catalog":["config"]}""")]
    [InlineData("""{"catalog":{"config":{"models":["claude-opus-5-5","claude-fable-5-2","claude-sonnet-5-5"]}}}""")]
    [InlineData("""{"catalog":{"config":{"models":[{"id":"claude-opus-5-5"},{"id":"claude-fable-5-2"},{"id":"claude-sonnet-5-5"}],"provider_alias_targets":{"opus":"claude-opus-5-5"}}}}""")]
    [InlineData("""{"catalog":{"config":{"models":[{"id":"\ud83d"},{"id":"claude-fable-5-2"},{"id":"claude-sonnet-5-5"}]}}}""")]
    [InlineData("""{"catalog":{},"catalog":{}}""")]
    public void Catalog_that_looks_wrong_gives_nothing(string? json) => Assert.Null(ClaudeModelCache.Parse(json));

    [Fact]
    public void Reads_the_newest_account_file_and_not_the_badges()
    {
        using var dir = new TempDir();
        var old = dir.File("old-account-cc.json");
        File.WriteAllText(old, Catalog.Replace("claude-mythos-5-2", "claude-mythos-5-1", StringComparison.Ordinal));
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
        File.WriteAllText(dir.File("new-account-cc.json"), Catalog);
        File.WriteAllText(dir.File("new-account-cc.badges.json"), "{}");
        File.SetLastWriteTimeUtc(dir.File("new-account-cc.badges.json"), DateTime.UtcNow.AddMinutes(1));

        Assert.Contains("claude-mythos-5-2", ClaudeModelCache.Read(dir.Path)!);
        Assert.Null(ClaudeModelCache.Read(dir.File("missing")));
    }

    // ---------------- Updater with the catalog ----------------

    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private sealed class CountingSource : IModelAliasSource
    {
        public int Calls { get; private set; }

        public Task<string?> FetchAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<string?>("### Model aliases\n**`opus`** **`sonnet`** **`haiku`** **`fable`**");
        }
    }

    [Fact]
    public async Task Account_list_is_used_at_every_start_without_the_docs()
    {
        using var dir = new TempDir();
        var store = new ConfigStore(dir.File("islebar.json"));
        store.Update((IsleBarSettings s) =>
        {
            s.ModelsChecked = Now.ToUnixTimeSeconds();   // the docs were checked just now
            return true;
        });
        var source = new CountingSource();

        var result = await new ModelAliasUpdater(store, source, () => ClaudeModelCache.Parse(Catalog)).RunOnceAsync(Now.AddMinutes(1));

        Assert.Equal(0, source.Calls);
        Assert.True(result.Changed);
        Assert.Equal(["opus", "sonnet", "haiku", "fable", "claude-opus-4-8", "claude-mythos-5-2"], store.Load().Models);
    }

    [Fact]
    public async Task Docs_are_used_when_the_account_list_cannot_be_read()
    {
        using var dir = new TempDir();
        var store = new ConfigStore(dir.File("islebar.json"));
        var source = new CountingSource();

        var result = await new ModelAliasUpdater(store, source, () => null).RunOnceAsync(Now);

        Assert.Equal(1, source.Calls);
        Assert.False(result.Changed);
    }

    // ---------------- Names an agent gives its models ----------------

    [Fact]
    public void Antigravity_lines_give_the_name_after_the_id()
    {
        var names = ModelCatalog.ParseLineNames(
            "Fetching available models...\ngemini-4-neon-high\tGemini 4 Neon (High)\ngemini-pro-orchestrator\tOrchestrator (Carbon)\nbare-id\n");

        Assert.Equal("Orchestrator (Carbon)", names["gemini-pro-orchestrator"]);
        Assert.Equal("Gemini 4 Neon (High)", names["gemini-4-neon-high"]);
        Assert.False(names.ContainsKey("bare-id"));
    }

    [Fact]
    public void Model_names_survive_a_save_and_load()
    {
        using var dir = new TempDir();
        var store = new ConfigStore(dir.File("islebar.json"));
        store.Update((IsleBarSettings s) =>
        {
            s.SetModelNames(Launch.AgentKind.Antigravity, new Dictionary<string, string> { ["gemini-pro-orchestrator"] = "Orchestrator (Carbon)" });
            return true;
        });

        var loaded = store.Load();

        Assert.Equal("Orchestrator (Carbon)", loaded.ModelNameFor(Launch.AgentKind.Antigravity, "gemini-pro-orchestrator"));
        Assert.Equal("Orchestrator (Carbon)", loaded.Clone().ModelNameFor(Launch.AgentKind.Antigravity, "gemini-pro-orchestrator"));
    }
}
