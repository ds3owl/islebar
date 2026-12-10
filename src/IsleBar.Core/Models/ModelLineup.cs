using System.Globalization;
using System.Text.RegularExpressions;

namespace IsleBar.Core.Models;

/// <summary>
/// Keeps a model list short (user 12-08): one entry per model name — its newest version — with the older versions put behind
/// "Older versions" instead of dropped (people still go back to one now and then; Claude Code's own picker and Codex's keep them
/// too). Each maker names its models by a pattern:
/// <list type="bullet">
/// <item>Claude: <c>claude-{name}-{version}</c> — <c>claude-opus-5-5</c>, <c>claude-mythos-5-2</c>, <c>claude-haiku-4-5-20251001</c>.
/// Its aliases (<c>opus</c>, <c>fable</c>) always mean the newest of their name.</item>
/// <item>OpenAI: <c>gpt-{version}-{name}</c> — <c>gpt-6.1-sol</c> is newer than <c>gpt-6-sol</c>.</item>
/// <item>Google: <c>gemini-{version}-{name}</c> — <c>gemini-4-neon</c>.</item>
/// </list>
/// An id that fits none of them (<c>gemini-pro-orchestrator</c>, an id someone typed) is never put away.
/// </summary>
public static partial class ModelLineup
{
    // claude-opus-5-5, claude-opus-5, claude-haiku-4-5-20251001 (the date is not part of the version)
    [GeneratedRegex(@"^claude-([a-z]+)-(\d{1,3}(?:-\d{1,2})?)(?:-\d{8})?$", RegexOptions.CultureInvariant)]
    private static partial Regex ClaudeId();

    // gpt-6.1-sol, gemini-4-neon — and gpt-5.5, a model without a name after its version
    [GeneratedRegex(@"^(gpt|gemini)-(\d{1,3}(?:\.\d{1,3})*)(?:-([a-z][a-z0-9-]*))?$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionThenName();

    // a Claude alias: opus, fable
    [GeneratedRegex(@"^[a-z]+$", RegexOptions.CultureInvariant)]
    private static partial Regex AliasWord();

    /// <summary>
    /// The newest of each model name, and the rest, both in the list's own order (the agent's order: Codex's priority, Claude's
    /// catalog). An id without a name pattern counts as newest.
    /// </summary>
    public static (IReadOnlyList<string> Newest, IReadOnlyList<string> Older) Split(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var all = ids.Distinct(StringComparer.Ordinal).ToList();
        var best = new Dictionary<string, (string Id, int[] Version)>(StringComparer.Ordinal);
        foreach (var id in all)
        {
            if (KeyOf(id) is { } key && (!best.TryGetValue(key.Name, out var held) || Compare(key.Version, held.Version) > 0))
            {
                best[key.Name] = (id, key.Version);
            }
        }

        bool IsNewest(string id) => KeyOf(id) is not { } key || best[key.Name].Id == id;
        return ([.. all.Where(IsNewest)], [.. all.Where(id => !IsNewest(id))]);
    }

    /// <summary>Whether this is a full Claude model id (<c>claude-mythos-5-2</c>).</summary>
    public static bool IsClaudeId(string id) => ClaudeId().IsMatch(id);

    /// <summary>
    /// How a model reads in the list (user 12-08: the same rule for every agent, not the ids): the newest of a name as the name
    /// (<c>Opus</c>, <c>Mythos</c>, <c>Sol</c>), an older version with its version (<c>Opus 4.8</c>, <c>Haiku 4.5</c>,
    /// <c>Sol 6</c>). <paramref name="withMaker"/> puts the maker in front, for an agent that mixes makers (Antigravity:
    /// <c>Gemini Neon</c>, <c>Claude Opus</c>). A model with no name after its version keeps the maker's own spelling
    /// (<c>GPT-5.5</c>). Null for an id that fits no pattern (<c>gemini-pro-orchestrator</c>) — the caller shows the agent's own
    /// name for it, or the id.
    /// </summary>
    public static string? Label(string id, bool older, bool withMaker)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (AliasWord().IsMatch(id))
        {
            return withMaker ? "Claude " + Capitalize(id) : Capitalize(id);
        }

        string maker, name, version;
        if (ClaudeId().Match(id) is { Success: true } claude)
        {
            (maker, name, version) = ("Claude", Words(claude.Groups[1].Value), claude.Groups[2].Value.Replace('-', '.'));
        }
        else if (VersionThenName().Match(id) is { Success: true } other)
        {
            maker = other.Groups[1].Value == "gpt" ? "GPT" : "Gemini";
            version = other.Groups[2].Value;
            if (!other.Groups[3].Success)
            {
                return $"{maker}-{version}";   // gpt-5.5 → GPT-5.5, as OpenAI writes it
            }

            name = Words(other.Groups[3].Value);
        }
        else
        {
            return null;
        }

        var label = withMaker ? $"{maker} {name}" : name;
        return older ? $"{label} {version}" : label;
    }

    /// <summary><c>sol</c> → Sol, <c>codex-max</c> → Codex Max.</summary>
    private static string Words(string name) => string.Join(' ', name.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(Capitalize));

    /// <summary>The model name an id belongs to and its version, or null when it fits no pattern.</summary>
    private static (string Name, int[] Version)? KeyOf(string id)
    {
        if (ClaudeId().Match(id) is { Success: true } claude)
        {
            return ("claude:" + claude.Groups[1].Value, Numbers(claude.Groups[2].Value, '-'));
        }

        if (VersionThenName().Match(id) is { Success: true } other)
        {
            return (other.Groups[1].Value + ":" + other.Groups[3].Value, Numbers(other.Groups[2].Value, '.'));   // gpt-5.5: "gpt:"
        }

        // an alias is the newest of its name by definition
        return AliasWord().IsMatch(id) ? ("claude:" + id, [int.MaxValue]) : null;
    }

    private static int[] Numbers(string version, char separator)
        => [.. version.Split(separator).Select(part => int.Parse(part, NumberStyles.None, CultureInfo.InvariantCulture))];

    /// <summary>Compares versions part by part; a missing part is 0 (6 = 6.0 &lt; 6.1).</summary>
    private static int Compare(int[] a, int[] b)
    {
        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var diff = (i < a.Length ? a[i] : 0).CompareTo(i < b.Length ? b[i] : 0);
            if (diff != 0)
            {
                return diff;
            }
        }

        return 0;
    }

    private static string Capitalize(string value) => char.ToUpperInvariant(value[0]) + value[1..];
}
