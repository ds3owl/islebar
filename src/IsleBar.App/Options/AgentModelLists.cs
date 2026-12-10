using IsleBar.App.Interop;
using IsleBar.Core.Configuration;
using IsleBar.Core.Launch;

namespace IsleBar.App.Options;

/// <summary>
/// Asks an agent for its own model list (user 12-02: new models come out almost daily, and only the agent knows which ones this
/// person's plan may use) — <c>codex debug models</c>, <c>agy models</c>, or the list command of an agent the person added. Run
/// hidden, off the UI thread, at most once per agent every six hours while the bar runs (and at each start, so a new model shows
/// after a restart; and again when asked to). A failure changes nothing: the buttons keep the list they had.
/// </summary>
internal static class AgentModelLists
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>After a failed ask (no network yet at logon, not signed in): the next try, instead of six hours later.</summary>
    private static readonly TimeSpan Retry = TimeSpan.FromMinutes(5);
    private static readonly Dictionary<string, DateTimeOffset> Asked = new(StringComparer.Ordinal);
    private static readonly object Gate = new();

    /// <summary>Whether this agent can tell its models (a list command exists).</summary>
    public static bool CanAsk(IsleBarSettings settings, string agent) => CommandFor(settings, agent) is not null;

    /// <summary>
    /// The agent's list when it differs from the stored one, else null (not due, no command, failed, empty or unchanged). A new
    /// list is already stored, in <paramref name="settings"/> and in the settings file.
    /// </summary>
    public static async Task<IReadOnlyList<string>?> AskAsync(IsleBarSettings settings, string agent, bool force = false)
    {
        var now = DateTimeOffset.UtcNow;
        lock (Gate)
        {
            if (!force && Asked.TryGetValue(agent, out var at) && now - at < Interval)
            {
                return null;
            }

            Asked[agent] = now;
        }

        if (CommandFor(settings, agent) is not { } command)
        {
            return null;
        }

        var profile = AgentProfiles.Get(agent, settings);
        var output = await Task.Run(() => Run(command));
        if (CommandFor(settings, agent) is not { } asked || !asked.SequenceEqual(command))
        {
            return null;   // the list command changed (or the agent went) while this one ran: its answer is old (review 12-02)
        }

        var models = output is null ? [] : profile.ParseModels(output);
        if (models.Count == 0)
        {
            lock (Gate)
            {
                Asked[agent] = now - Interval + Retry;   // review 12-02: a failure kept the list empty for six hours
            }

            AppLog.Write($"models: {agent} gave no list");
            return null;
        }

        // Codex tells each model's effort levels in the same output (12-02)
        var efforts = profile.ParseEfforts(output!);
        var names = profile.ParseNames(output!);   // agy: "Orchestrator (Carbon)" (12-08)
        if (models.SequenceEqual(settings.RawModelsFor(agent)) && SameEfforts(efforts, settings.AgentEfforts.GetValueOrDefault(agent))
            && SameNames(names, settings.AgentModelNames.GetValueOrDefault(agent)))
        {
            return null;
        }

        // into the file at once: saving settings takes the lists from the file (they are written in the background), so a list
        // only held in memory was put back to the old one by the next save (PC 12-02, Codex in the settings window)
        settings.SetRawModels(agent, models);
        settings.SetEfforts(agent, efforts);
        settings.SetModelNames(agent, names);
        Store.Update((IsleBarSettings s) =>
        {
            s.SetRawModels(agent, models);
            s.SetEfforts(agent, efforts);
            s.SetModelNames(agent, names);
            return true;
        });
        AppLog.Write($"models: {agent} now lists {models.Count}");
        return models;
    }

    private static readonly ConfigStore Store = new(AppPaths.SettingsFile);

    private static bool SameEfforts(IReadOnlyDictionary<string, IReadOnlyList<string>> fresh, Dictionary<string, List<string>>? stored)
        => (stored?.Count ?? 0) == fresh.Count
           && fresh.All(p => stored!.TryGetValue(p.Key, out var levels) && levels.SequenceEqual(p.Value));

    private static bool SameNames(IReadOnlyDictionary<string, string> fresh, Dictionary<string, string>? stored)
        => (stored?.Count ?? 0) == fresh.Count && fresh.All(p => stored!.TryGetValue(p.Key, out var name) && name == p.Value);

    /// <summary>The full command to run (program resolved), or null.</summary>
    private static IReadOnlyList<string>? CommandFor(IsleBarSettings settings, string agent)
    {
        var profile = AgentProfiles.Get(agent, settings);
        IReadOnlyList<string> argv;
        if (profile is CustomAgentProfile)
        {
            if (settings.CustomAgents.FirstOrDefault(a => a.Id == agent) is not { ModelsCommand.Length: > 0 } custom)
            {
                return null;
            }

            // the list command's own program (it may differ from the agent's), found the same way as the agent's
            var parts = CommandLine.Split(custom.ModelsCommand);
            var program = ClaudeExecutable.Resolve(new CustomAgentProfile(new CustomAgent { Id = agent, Command = custom.ModelsCommand }));
            argv = [program, .. parts.Skip(1)];
        }
        else if (profile.ModelListArgs is { } args && profile.Name == agent)
        {
            argv = [ClaudeExecutable.Resolve(profile), .. args];
        }
        else
        {
            return null;
        }

        if (!File.Exists(argv[0]))
        {
            return null;
        }

        if (argv[0].EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || argv[0].EndsWith(".bat", StringComparison.OrdinalIgnoreCase))
        {
            // npm's codex.cmd: started through node and its script, never through cmd.exe (same as launching)
            if (NpmShim.Unwrap(argv[0], File.Exists, File.ReadAllText, Environment.GetEnvironmentVariable("PATH")) is not { } direct)
            {
                return null;
            }

            argv = [.. direct, .. argv.Skip(1)];
        }

        return argv;
    }

    private static TimeSpan Remaining(DateTime until) => until > DateTime.UtcNow ? until - DateTime.UtcNow : TimeSpan.Zero;

    /// <summary>Standard output of a hidden run, or null when it failed or took too long.</summary>
    private static string? Run(IReadOnlyList<string> argv)
    {
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo(argv[0])
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,   // nothing to read: a tool that asks something gets end-of-input instead of waiting
                StandardOutputEncoding = new System.Text.UTF8Encoding(false),
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            };
            foreach (var arg in argv.Skip(1))
            {
                start.ArgumentList.Add(arg);
            }

            start.Environment["NO_COLOR"] = "1";
            using var process = System.Diagnostics.Process.Start(start);
            if (process is null)
            {
                return null;
            }

            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();   // drained, or a chatty tool blocks on a full pipe
            var until = DateTime.UtcNow + Limit;
            if (!process.WaitForExit(Limit) || !output.Wait(Remaining(until)))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception ex) when (ex is InvalidOperationException or AggregateException)
                {
                    // ended just now, or a child could not be stopped
                }

                AppLog.Write($"models: {Path.GetFileName(argv[0])} took longer than {Limit.TotalSeconds:0} s");
                return null;
            }

            // read with the same limit: a program that left a child holding its output never ends the stream (review 12-02)
            return process.ExitCode == 0 ? output.Result : null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            AppLog.Write($"models: could not run {Path.GetFileName(argv[0])} — {ex.Message}");
            return null;
        }
    }
}
