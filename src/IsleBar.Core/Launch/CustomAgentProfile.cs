using IsleBar.Core.Configuration;
using IsleBar.Core.Models;

namespace IsleBar.Core.Launch;

/// <summary>
/// An agent the person added in settings (<see cref="CustomAgent"/>): its command line with <c>{prompt}</c>, and an optional model
/// option with <c>{model}</c>. Only the model option is offered — session, permissions, effort and remote control differ per tool
/// and are part of the command the person wrote.
/// </summary>
public sealed class CustomAgentProfile(CustomAgent agent) : IAgentProfile
{
    public const string PromptToken = "{prompt}";
    public const string ModelToken = "{model}";

    private readonly CustomAgent _agent = agent ?? throw new ArgumentNullException(nameof(agent));
    private readonly IReadOnlyList<string> _command = CommandLine.Split(agent.Command);

    public string Name => _agent.Id;

    /// <summary>The program, as typed (<c>opencode</c>, <c>aider.exe</c>, a full path…).</summary>
    public string Program => _command.Count > 0 ? _command[0] : string.Empty;

    /// <summary>
    /// A bare name is looked for as .exe, then .cmd/.bat (npm installs — started through their script, never cmd.exe), then as
    /// typed; a name with an extension or a full path only as typed.
    /// </summary>
    public IReadOnlyList<string> WindowsFileNames => Program.Length == 0 ? ["?"]
        : Path.HasExtension(Program) ? [Program]
        : [Program + ".exe", Program + ".cmd", Program + ".bat", Program];

    public string WindowsFileName => WindowsFileNames[0];

    public IReadOnlyList<string> FallbackRelativePaths { get; } = [];

    public IReadOnlyList<string> DefaultModels { get; } = [];

    public bool SupportsModelAutoUpdate => false;

    /// <summary>Models come from the person's own list command (run by the app, which resolves its program separately).</summary>
    public IReadOnlyList<string> ParseModels(string output) => ModelCatalog.ParseLines(output);

    public bool Supports(string option) => option == LaunchOptionDefs.Model && _agent.ModelArgs.Trim().Length > 0;

    public IReadOnlyList<string> BuildArgs(string executablePath, string? question, LaunchOptions options)
    {
        ArgumentException.ThrowIfNullOrEmpty(executablePath);
        ArgumentNullException.ThrowIfNull(options);

        var q = (question ?? string.Empty).Trim();
        if (q.StartsWith('-'))
        {
            q = " " + q;   // the question, not an option
        }

        var args = new List<string> { executablePath };
        var placed = false;
        foreach (var token in _command.Skip(1))
        {
            if (token == PromptToken)
            {
                placed = true;
                if (q.Length > 0)
                {
                    args.Add(q);
                }
                else if (args.Count > 1 && args[^1].StartsWith('-'))
                {
                    args.RemoveAt(args.Count - 1);   // "--message {prompt}" with no question: the option goes too (review 12-02)
                }
            }
            else if (token.Contains(PromptToken, StringComparison.Ordinal))
            {
                placed = true;   // "--message={prompt}": with no question the whole option goes
                if (q.Length > 0)
                {
                    args.Add(token.Replace(PromptToken, q, StringComparison.Ordinal));
                }
            }
            else
            {
                args.Add(token);
            }
        }

        if (Supports(LaunchOptionDefs.Model) && options.Model is { Length: > 0 } model && model != "default" && ModelCatalog.IsUsableName(model))
        {
            var modelArgs = CommandLine.Split(_agent.ModelArgs);
            var given = false;
            foreach (var token in modelArgs)
            {
                given |= token.Contains(ModelToken, StringComparison.Ordinal);
                args.Add(token.Replace(ModelToken, model, StringComparison.Ordinal));
            }

            if (!given)
            {
                args.Add(model);   // "--model" alone: the model follows it
            }
        }

        if (!placed && q.Length > 0)
        {
            args.Add(q);
        }

        return args;
    }
}
