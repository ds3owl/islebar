using System.Text.Json;
using System.Text.Json.Nodes;

namespace IsleBar.Core.Models;

/// <summary>
/// The models this person's Claude account may use, as Claude Code itself keeps them (user 12-08: like Codex and Antigravity, the
/// agent's own list — the docs table has only the four public aliases, so a model like Mythos that only some accounts get never
/// showed). Claude Code fetches it about once an hour into <c>~/.claude/cache/model-catalog/&lt;account&gt;-cc.json</c>:
/// <c>catalog.config.models[].id</c> in its picker's order, and <c>catalog.config.provider_alias_targets</c> (alias → the id it
/// stands for now). This file is not documented, so anything unexpected gives null and the docs list is used instead.
/// </summary>
public static class ClaudeModelCache
{
    /// <summary>Bigger than any real catalog (about 20 KB): something else, not read.</summary>
    private const long MaxBytes = 2 * 1024 * 1024;

    /// <summary>Where Claude Code keeps it (<c>CLAUDE_CONFIG_DIR</c> moves the whole <c>.claude</c> folder).</summary>
    public static string DefaultFolder
    {
        get
        {
            var root = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } custom
                ? custom
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
            return Path.Combine(root, "cache", "model-catalog");
        }
    }

    /// <summary>The list from the newest catalog file in <paramref name="folder"/> (the account signed in last), or null.</summary>
    public static IReadOnlyList<string>? Read(string folder)
    {
        try
        {
            var file = new DirectoryInfo(folder).Exists
                ? new DirectoryInfo(folder).EnumerateFiles("*.json")
                    .Where(f => f.Name.EndsWith("-cc.json", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .FirstOrDefault()
                : null;
            return file is null || file.Length > MaxBytes ? null : Parse(File.ReadAllText(file.FullName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>
    /// The launch values, in the catalog's order: a model its alias stands for as the alias (<c>opus</c> — Opus is then started
    /// with the long context, and an older saved choice stays valid), every other one as its id (<c>claude-mythos-5-2</c>).
    /// Null when the file can't be read or names fewer than <see cref="ModelAliasParser.MinimumTrusted"/> models.
    /// </summary>
    public static IReadOnlyList<string>? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return ListIn((JsonNode.Parse(json) as JsonObject)?["catalog"]?["config"] as JsonObject);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
        {
            // not JSON, or not the shape we know: a text or a list where an object was, a key twice (review 12-25 — only the first was
            // caught, and the docs were never asked)
            return null;
        }
    }

    private static IReadOnlyList<string>? ListIn(JsonObject? config)
    {
        if (config?["models"] is not JsonArray models)
        {
            return null;
        }

        var aliasOf = new Dictionary<string, string>(StringComparer.Ordinal);
        if (config["provider_alias_targets"] is JsonObject targets)
        {
            foreach (var (alias, node) in targets)
            {
                if (node?["default"] is JsonValue value && value.TryGetValue<string>(out var id)
                    && alias.All(char.IsAsciiLetterLower) && alias.Length > 0 && !ModelAliasParser.Special.Contains(alias))
                {
                    aliasOf.TryAdd(id, alias);
                }
            }
        }

        var list = new List<string>();
        foreach (var node in models)
        {
            if (node?["id"] is JsonValue value && value.TryGetValue<string>(out var id) && ModelLineup.IsClaudeId(id))
            {
                var launch = aliasOf.GetValueOrDefault(id, id);
                if (!list.Contains(launch, StringComparer.Ordinal))
                {
                    list.Add(launch);
                }
            }
        }

        return list.Count >= ModelAliasParser.MinimumTrusted ? list.Take(ModelCatalog.MaxModels).ToList() : null;
    }
}
