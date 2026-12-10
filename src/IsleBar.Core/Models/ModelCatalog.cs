using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace IsleBar.Core.Models;

/// <summary>
/// Reads the model lists the agents print about themselves (user 12-02: new models come out almost daily — an IsleBar update for
/// each one can't keep up, and only the agent knows which models this person's plan may use).
/// <list type="bullet">
/// <item><c>codex debug models</c>: JSON, <c>models[]</c> with <c>slug</c>, <c>visibility</c> ("list" = shown in Codex's own picker)
/// and <c>priority</c> (its order).</item>
/// <item><c>agy models</c> and agents the person added: one model per line, its id first (<c>gemini-4-hydrogen-high\tGemini 4
/// Hydrogen (High)</c>).</item>
/// </list>
/// Anything unreadable gives an empty list, and the caller then keeps the list it had.
/// </summary>
public static partial class ModelCatalog
{
    /// <summary>Most models kept from one list — a broken command printing a whole file must not become a thousand buttons.</summary>
    public const int MaxModels = 40;

    /// <summary>
    /// Effort levels, lightest first: the endings of Antigravity ids (<c>gemini-4-hydrogen-high</c>) and Codex's
    /// <c>supported_reasoning_levels</c> (<c>ultra</c> on gpt-6-sol, PC 12-02).
    /// </summary>
    public static readonly IReadOnlyList<string> EffortSuffixes = ["minimal", "low", "medium", "high", "xhigh", "max", "ultra"];

    /// <summary>The effort list shown while an agent hasn't told its own: Claude Code's (<c>claude --help</c>, PC 12-02).</summary>
    public static readonly IReadOnlyList<string> DefaultEfforts = ["low", "medium", "high", "xhigh", "max"];

    /// <summary>No levels known.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> NoEfforts = new Dictionary<string, IReadOnlyList<string>>();

    // a model id: no spaces, starts with a letter or digit
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._:/@\[\]\-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    /// <summary>The ids Codex lists in its own picker, in its order. Hidden ones (internal reviewers, reserves) are left out.</summary>
    public static IReadOnlyList<string> ParseCodex(string? json) => [.. CodexListed(json).Select(m => m.Slug)];

    /// <summary>The effort levels of each model Codex lists (<c>supported_reasoning_levels[].effort</c>).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ParseCodexEfforts(string? json)
    {
        var efforts = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (slug, model) in CodexListed(json))
        {
            if (model["supported_reasoning_levels"] is JsonArray levels)
            {
                var list = levels.OfType<JsonObject>().Select(l => Text(l, "effort")).OfType<string>().Where(IsEffortName).Distinct().ToList();
                if (list.Count > 0)
                {
                    efforts[slug] = list;
                }
            }
        }

        return efforts;
    }

    private static IReadOnlyList<(string Slug, JsonObject Model)> CodexListed(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        JsonArray? models;
        try
        {
            models = (JsonNode.Parse(json) as JsonObject)?["models"] as JsonArray;
        }
        catch (JsonException)
        {
            return [];
        }

        if (models is null)
        {
            return [];
        }

        var found = new List<(string Slug, double Priority, int Index, JsonObject Model)>();
        for (var i = 0; i < models.Count; i++)
        {
            if (models[i] is not JsonObject model || Text(model, "slug") is not { } slug || !IsId(slug))
            {
                continue;
            }

            if (Text(model, "visibility") is { } visibility && visibility != "list")
            {
                continue;
            }

            var priority = model["priority"] is JsonValue p && p.TryGetValue<double>(out var value) ? value : double.MaxValue;
            found.Add((slug, priority, i, model));
        }

        return [.. found.OrderBy(m => m.Priority).ThenBy(m => m.Index).DistinctBy(m => m.Slug, StringComparer.Ordinal).Take(MaxModels)
            .Select(m => (m.Slug, m.Model))];
    }

    /// <summary>The first word of every line that looks like a model id, in order, without repeats.</summary>
    public static IReadOnlyList<string> ParseLines(string? output)
    {
        var ids = new List<string>();
        foreach (var (id, _) in ModelLines(output))
        {
            if (!ids.Contains(id, StringComparer.Ordinal))
            {
                ids.Add(id);
            }
        }

        return ids.Count > MaxModels ? ids[..MaxModels] : ids;
    }

    /// <summary>
    /// The name each line gives after its id (<c>gemini-pro-orchestrator\tOrchestrator (Carbon)</c> → "Orchestrator (Carbon)",
    /// user 12-08). Lines with only an id give none.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ParseLineNames(string? output)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, rest) in ModelLines(output))
        {
            if (IsModelName(rest) && names.Count < MaxModels)
            {
                names.TryAdd(id, rest);
            }
        }

        return names;
    }

    /// <summary>Whether a model's name may be shown: one short line.</summary>
    public static bool IsModelName(string? name) => name is { Length: > 0 and <= 60 } n && n.Trim() == n && !n.Any(char.IsControl);

    /// <summary>Each line that starts with a model id: the id and the rest of the line (trimmed, maybe empty).</summary>
    private static IEnumerable<(string Id, string After)> ModelLines(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            yield break;
        }

        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length > 1 && line[0] is '-' or '*' or '•' && line[1] == ' ')
            {
                line = line[2..].TrimStart();   // a list item ("- gpt-x") — the id follows the bullet
            }

            if (line.EndsWith(':') || line.EndsWith("...", StringComparison.Ordinal) || line.EndsWith('…'))
            {
                continue;   // a heading ("Available models:") or a progress line ("Fetching available models...")
            }

            var cut = line.IndexOfAny([' ', '\t']);
            var first = cut < 0 ? line : line[..cut];
            if (first.EndsWith(':') || (first.Length > 1 && first.All(char.IsAsciiLetterUpper)))
            {
                continue;   // "Note: …", or a table's header row ("NAME  ID  SIZE" of ollama list) — review 12-02
            }

            if (first.Length > 0 && IsId(first))
            {
                yield return (first, cut < 0 ? string.Empty : line[cut..].Trim());
            }
        }
    }

    /// <summary>
    /// One button per model family: <c>gemini-4-hydrogen-low/-medium/-high/-xhigh</c> become <c>gemini-4-hydrogen</c>, and the
    /// effort option picks the variant (<c>agy --model gemini-4-hydrogen --effort high</c> — checked on PC 12-02). An id without
    /// effort variants stays as it is — and so does one alone in its family: <c>gemini-4-ultra</c> is a model, not "gemini-4" at
    /// ultra (review 12-02).
    /// </summary>
    public static IReadOnlyList<string> Families(IEnumerable<string> ids)
    {
        var all = ids.ToList();
        var families = new List<string>();
        foreach (var id in all)
        {
            var family = FoldedFamily(id, all) ?? id;
            if (!families.Contains(family, StringComparer.Ordinal))
            {
                families.Add(family);
            }
        }

        return families;
    }

    /// <summary>
    /// The effort levels of each model family in an id list (<c>gemini-4-hydrogen-low/-high</c> → hydrogen: low, high). A listed
    /// model without variants has none (an empty list): it is started without an effort, which agy would refuse (review 12-02).
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> FamilyEfforts(IEnumerable<string> ids)
    {
        var all = ids.ToList();
        var efforts = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var group in all.Select(id => (Family: FoldedFamily(id, all), Id: id)).Where(x => x.Family is not null).GroupBy(x => x.Family!, StringComparer.Ordinal))
        {
            var levels = group.Select(x => x.Id[(group.Key.Length + 1)..]).ToHashSet(StringComparer.Ordinal);
            efforts[group.Key] = [.. EffortSuffixes.Where(levels.Contains)];
        }

        foreach (var id in all.Where(id => FoldedFamily(id, all) is null))
        {
            efforts.TryAdd(id, []);
        }

        return efforts;
    }

    /// <summary>The family an id folds into: only when the list has two or more variants of it.</summary>
    private static string? FoldedFamily(string id, IReadOnlyList<string> ids)
        => FamilyOf(id) is { } family && ids.Count(other => FamilyOf(other) == family) >= 2 ? family : null;

    /// <summary>
    /// The effort list for one agent: every level any of its models has, lightest first (a level the chosen model lacks is
    /// lowered when it starts — <see cref="EffortToSend"/>). Nothing known: <see cref="DefaultEfforts"/>.
    /// </summary>
    public static IReadOnlyList<string> EffortChoices(IReadOnlyDictionary<string, IReadOnlyList<string>> efforts)
    {
        if (efforts.Count == 0)
        {
            return DefaultEfforts;
        }

        // known models without any level: only "default" is offered
        var all = efforts.Values.SelectMany(l => l).Distinct(StringComparer.Ordinal).ToList();

        return [.. EffortSuffixes.Where(all.Contains), .. all.Where(l => !EffortSuffixes.Contains(l))];
    }

    /// <summary>
    /// The effort to start with: null for "default"; the chosen level if the model has it, otherwise the nearest lighter one it
    /// has (agy refuses a level its model lacks — "gemini-4-hydrogen has no \"max\" effort" — and the session ended at once,
    /// PC 12-02). With no model chosen (the agent's own default, which the lists don't name), or one whose levels aren't known
    /// (typed), a level every listed model has — a guess that ended the session was worse than a lighter level (review 12-02).
    /// Only with nothing known at all is the level passed as chosen.
    /// </summary>
    public static string? EffortToSend(IReadOnlyDictionary<string, IReadOnlyList<string>> efforts, string? model, string? effort)
    {
        if (effort is not { Length: > 0 } || effort == "default")
        {
            return null;
        }

        if (model is { Length: > 0 } && model != "default" && efforts.TryGetValue(model, out var levels))
        {
            return Nearest(levels, effort);
        }

        if (efforts.Count == 0)
        {
            return effort;
        }

        // models without levels take none, so they don't narrow the others' (review 12-02)
        var listed = efforts.Values.Where(l => l.Count > 0).ToList();
        if (listed.Count == 0)
        {
            return null;
        }

        var common = listed.Skip(1).Aggregate(listed[0].ToList(), (all, next) => [.. all.Intersect(next)]);
        return Nearest(common, effort);
    }

    /// <summary>The level if listed, else the nearest lighter listed one, else the lightest listed one; null if none is listed.</summary>
    private static string? Nearest(IReadOnlyList<string> levels, string effort)
    {
        if (levels.Contains(effort))
        {
            return effort;
        }

        var wanted = EffortSuffixes.ToList().IndexOf(effort);
        for (var i = wanted; i >= 0; i--)
        {
            if (levels.Contains(EffortSuffixes[i]))
            {
                return EffortSuffixes[i];
            }
        }

        return EffortSuffixes.FirstOrDefault(levels.Contains) ?? levels.FirstOrDefault();
    }

    /// <summary>A stored effort value may be any short id-like word: agents add levels (Codex's "ultra").</summary>
    public static bool IsEffortName(string? name) => name is { Length: > 0 and <= 20 } && IdPattern().IsMatch(name);

    /// <summary>The id without its effort ending, or null if it has none.</summary>
    public static string? FamilyOf(string id)
    {
        foreach (var suffix in EffortSuffixes)
        {
            if (id.Length > suffix.Length + 1 && id.EndsWith("-" + suffix, StringComparison.Ordinal))
            {
                return id[..^(suffix.Length + 1)];
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a typed model name may be passed on (the "type a model" box): not empty, not too long, no line breaks, and not
    /// starting with "-" — it is handed over as the value of the model option and must not turn into an option of its own.
    /// </summary>
    public static bool IsUsableName(string? name)
        => name is { Length: > 0 and <= 80 } n && n.Trim() == n && !n.StartsWith('-') && !n.Any(char.IsControl);

    private static bool IsId(string text) => text.Length <= 80 && IdPattern().IsMatch(text);

    private static string? Text(JsonObject root, string key)
        => root[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
