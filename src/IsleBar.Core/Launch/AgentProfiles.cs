using IsleBar.Core.Configuration;

namespace IsleBar.Core.Launch;

/// <summary>Finds an agent by name. Unknown names fall back to Claude.</summary>
public static class AgentProfiles
{
    public static readonly IReadOnlyList<IAgentProfile> All = [ClaudeProfile.Instance, CodexProfile.Instance, AntigravityProfile.Instance];

    /// <summary>
    /// The profile matching the name. Falls back to <see cref="ClaudeProfile"/> so launching is not
    /// blocked even if a corrupted settings file supplies an unknown value.
    /// </summary>
    public static IAgentProfile Get(string? name)
    {
        foreach (var p in All)
        {
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return p;
            }
        }

        return ClaudeProfile.Instance;
    }

    /// <summary>Like <see cref="Get(string?)"/>, and also the agents the person added (their definitions live in the settings).</summary>
    public static IAgentProfile Get(string? name, IsleBarSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return AgentKind.IsCustom(name) && settings.CustomAgents.FirstOrDefault(a => a.Id == name) is { } custom
            ? new CustomAgentProfile(custom)
            : Get(name);
    }

    /// <summary>Shown name: "Claude", "Codex", "Antigravity", or the name the person gave an agent they added.</summary>
    public static string LabelOf(string? name, IsleBarSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return AgentKind.IsCustom(name)
            ? settings.CustomAgents.FirstOrDefault(a => a.Id == name) is { Name.Length: > 0 } custom ? AgentKind.Label(custom.Name.Trim()) : "AI"
            : AgentKind.Label(name);
    }
}
