namespace IsleBar.Core.Configuration;

/// <summary>
/// An AI command line the person added in settings (user 12-02: people use more than Claude, Codex and Gemini). IsleBar starts it
/// with the question and, if given, a model; its notices come through <c>islebar push</c> from that tool's own hook or notify setting.
/// </summary>
public sealed class CustomAgent
{
    /// <summary>The value stored in <see cref="IsleBarSettings.Agent"/> ("custom-1"…). Never shown.</summary>
    public string Id { get; set; } = "";

    /// <summary>Shown in settings, on the island and in the placeholder ("Ask OpenCode").</summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// The command line, e.g. <c>opencode {prompt}</c> or <c>aider --message {prompt}</c>. <c>{prompt}</c> becomes the question as
    /// one argument (dropped with no question); without it the question goes last.
    /// </summary>
    public string Command { get; set; } = "";

    /// <summary>How a model is given, e.g. <c>--model {model}</c>. Empty: the agent takes no model from IsleBar.</summary>
    public string ModelArgs { get; set; } = "";

    /// <summary>A command that prints the agent's models, one per line, id first (e.g. <c>opencode models</c>). Optional.</summary>
    public string ModelsCommand { get; set; } = "";

    public CustomAgent Clone() => new() { Id = Id, Name = Name, Command = Command, ModelArgs = ModelArgs, ModelsCommand = ModelsCommand };

    /// <summary>The next free id ("custom-1", "custom-2"…).</summary>
    public static string NextId(IEnumerable<CustomAgent> existing)
    {
        var used = existing.Select(a => a.Id).ToHashSet(StringComparer.Ordinal);
        for (var i = 1; ; i++)
        {
            var id = Launch.AgentKind.CustomPrefix + i;
            if (!used.Contains(id))
            {
                return id;
            }
        }
    }
}
