using System.Text.Json;
using IsleBar.Core.Launch;

namespace IsleBar.Core.Island;

/// <summary>Desktop turns share an app-server PID. A short state-file prefix cannot identify a conversation.</summary>
public static class CodexDesktop
{
    /// <summary>Use only the ID in the hook's file name. Never open the conversation to find out which one it is.</summary>
    public static Guid? ThreadId(string? transcript)
    {
        if (transcript is null || !transcript.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var file = transcript.AsSpan((transcript.LastIndexOfAny(['/', '\\']) + 1)..^6);
        return file.Length >= 37 && file[^37] == '-' && file.StartsWith("rollout-", StringComparison.Ordinal)
            && Guid.TryParseExact(file[^36..], "D", out var id) && id != Guid.Empty ? id : null;
    }

    /// <summary>Only a local Codex thread can acknowledge an IsleBar hook. No home, settings, remote or ChatGPT routes.</summary>
    public static Guid? ParseRoute(string? value)
    {
        const string prefix = "/local/";
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(value);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("route", out var route)
                && route.ValueKind == JsonValueKind.String && route.GetString() is { } path
                && path.Length == prefix.Length + 36 && path.StartsWith(prefix, StringComparison.Ordinal)
                && Guid.TryParseExact(path.AsSpan(prefix.Length), "D", out var id) && id != Guid.Empty ? id : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // New hooks include the whole ID in the state file name, even if Stop arrived without a prompt.
    private static Guid? ThreadOf(ActivityState state)
    {
        var fromHook = ThreadId(state.Transcript);
        var name = Path.GetFileNameWithoutExtension(state.SourcePath);
        if (name is null || !name.StartsWith("codex_", StringComparison.Ordinal)
            || !Guid.TryParseExact(name.AsSpan("codex_".Length), "N", out var id))
        {
            return fromHook;
        }

        return fromHook is null || fromHook == id ? id : null;
    }

    public static bool Seen(ActivityState state, DateTimeOffset input, Guid? first, Guid? second)
        => state.Kind == ActivityKind.AgentDone && state.Agent == AgentKind.Codex
            && state.UpdatedAt != default && state.UpdatedAt < input
            && first.HasValue && first == second && first == ThreadOf(state);
}
