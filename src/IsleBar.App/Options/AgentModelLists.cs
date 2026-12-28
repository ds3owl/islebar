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
            lock (Gate)
            {
                Asked.Remove(agent);   // nothing was asked: once its program is there (installed, repaired), the next look asks
            }

            return null;
        }

        var profile = AgentProfiles.Get(agent, settings);
        var output = await Task.Run(() => Run(command, Limit, "models"));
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

        return Startable(argv);
    }

    /// <summary>The command as it has to be started, or null if its program isn't there.</summary>
    internal static IReadOnlyList<string>? Startable(IReadOnlyList<string> argv)
    {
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

        // A text file in the place of the program (npm 12 without the package's install step): Windows would put up a message
        // box for every hidden start.
        return ProgramFile.CanStart(argv[0], ReadStart) ? argv : null;
    }

    /// <summary>The first bytes of a file, fewer if it is shorter.</summary>
    internal static byte[] ReadStart(string path, int count)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[count];
        var read = file.Read(bytes, 0, count);
        return read == count ? bytes : bytes[..read];
    }

    private static TimeSpan Remaining(DateTime until) => until > DateTime.UtcNow ? until - DateTime.UtcNow : TimeSpan.Zero;

    /// <summary>Standard output of a hidden run, or null when it failed or took too long.</summary>
    /// <param name="purpose">What it is for, as the log says it.</param>
    /// <param name="endTree">Whether what it started ends with it when it took too long.</param>
    /// <param name="outsideSession">Whether the variables of a Claude Code session the bar was launched from are kept from it.</param>
    internal static string? Run(IReadOnlyList<string> argv, TimeSpan limit, string purpose, bool endTree = true, bool outsideSession = false)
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

            if (outsideSession)
            {
                ClaudeSessionVariables.Remove(start.Environment);
            }

            start.Environment["NO_COLOR"] = "1";
            using var process = System.Diagnostics.Process.Start(start);
            if (process is null)
            {
                return null;
            }

            process.StandardInput.Close();
            using var standardOutput = process.StandardOutput;   // once used, they are not closed with the process
            using var standardError = process.StandardError;
            var output = standardOutput.ReadToEndAsync();
            var errors = standardError.ReadToEndAsync();   // drained, or a chatty tool blocks on a full pipe
            foreach (var reading in new[] { output, errors })
            {
                // one that is still waiting when the pipe is closed below ends in an error nobody has to hear of
                _ = reading.ContinueWith(static r => r.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            }

            var until = DateTime.UtcNow + limit;
            if (!process.WaitForExit(limit) || !output.Wait(Remaining(until)))
            {
                try
                {
                    process.Kill(endTree);
                }
                catch (Exception ex) when (ex is InvalidOperationException or AggregateException)
                {
                    // ended just now, or a child could not be stopped
                }

                AppLog.Write($"{purpose}: {Path.GetFileName(argv[0])} took longer than {limit.TotalSeconds:0} s");
                return null;
            }

            // read with the same limit: a program that left a child holding its output never ends the stream (review 12-02)
            return process.ExitCode == 0 ? output.Result : null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            AppLog.Write($"{purpose}: could not run {Path.GetFileName(argv[0])} — {ex.Message}");
            return null;
        }
    }
}
