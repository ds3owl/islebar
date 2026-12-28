using IsleBar.Core.Launch;

namespace IsleBar.App.Interop;

/// <summary>
/// Connects or disconnects Claude Code / Codex from inside the app (10-01) — the Store build has no setup program to do it,
/// and the setup build gets a way to undo it without uninstalling. Runs the same <c>hooks.ps1</c> the installer uses,
/// pointed at this build's CLI, so both builds write identical hooks.
/// </summary>
internal static class HookConnector
{
    /// <summary>The "connect" card's open value that means "connect now" rather than "open a page".</summary>
    public const string Command = "islebar:connect";

    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string ClaudeSettings = Path.Combine(   // the folder Claude Code itself uses (review 12-22), like AppPaths.CodexHome
        Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } claudeHome ? claudeHome : Path.Combine(Home, ".claude"), "settings.json");
    private static readonly string CodexHooks = Path.Combine(AppPaths.CodexHome, "hooks.json");

    /// <summary>One connect/disconnect at a time: two scripts editing the same JSON at once lose one of the edits.</summary>
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    /// <summary>Antigravity CLI's hooks file (12-02).</summary>
    private static readonly string AntigravityHooks = Path.Combine(Home, ".gemini", "config", "hooks.json");

    /// <summary>Whether Claude Code's, Codex's or Antigravity's settings already call IsleBar (one of them is enough). Never throws.</summary>
    public static bool IsConnected => Calls(ClaudeSettings) || Calls(CodexHooks) || Calls(AntigravityHooks);

    /// <summary>
    /// Connected before this agent was installed (or chosen): its hooks are missing although the person said yes to connecting.
    /// Choosing it then adds them, like connecting again would. It was so for Antigravity only — Claude Code or Codex installed
    /// later stayed dark under a switch that said "on" (review 12-25).
    /// </summary>
    public static bool Misses(string agent)
    {
        var (folder, file) = agent switch
        {
            AgentKind.Claude => (Path.GetDirectoryName(ClaudeSettings), ClaudeSettings),
            AgentKind.Codex => (Path.GetDirectoryName(CodexHooks), CodexHooks),
            AgentKind.Antigravity => (Path.Combine(Home, ".gemini"), AntigravityHooks),
            _ => ((string?)null, ""),
        };
        return Directory.Exists(folder) && !Calls(file) && IsConnected;
    }

    /// <summary>
    /// What the "connect" switch shows: connected, and the chosen agent with the others. One installed after connecting stayed dark
    /// under a switch that said "on", and as it was the chosen one already, choosing it was no way out either.
    /// </summary>
    public static bool IsConnectedWith(string agent) => IsConnected && !Misses(agent);

    private static bool Calls(string file)
    {
        try
        {
            return File.Exists(file) && File.ReadAllText(file).Contains("islebar.exe", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Adds (true) or removes (false) IsleBar's hooks. Returns whether the script ran cleanly.</summary>
    /// <param name="agent">Only this agent's (<see cref="AgentKind"/>), so that a hook or status line the person took out of another
    /// one stays out. Null = every agent's.</param>
    public static bool Set(bool connect, string? agent = null)
    {
        OneAtATime.Wait();
        try
        {
            // Whatever the script manages: it reports failure when one agent's file can't be changed, with the others already done. The
            // choice was forgotten then, and the next setup connected them all again (review 12-25). The log says which one failed.
            RememberChoice(connect);
            return Run(connect ? "-Apply" : "-Revert", agent);
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    /// <summary>The version whose <see cref="RefreshAfterUpdate"/> is done.</summary>
    private static readonly string RefreshedFile = Path.Combine(AppPaths.DataDirectory, "hooks_refreshed.txt");

    /// <summary>
    /// First start of a new version: brings the hooks that call this build up to date. The one-click update and the Store never run
    /// the installer's connect step, so a command corrected in a new version didn't reach those people (review 12-25). Adds
    /// nothing — a hook or status line the person took out stays out. Takes a second or two: not on the UI thread.
    /// </summary>
    public static void RefreshAfterUpdate()
    {
        var version = SystemWatch.UpdateWatcher.RunningVersion.ToString(3);
        try
        {
            if (File.Exists(RefreshedFile) && File.ReadAllText(RefreshedFile).Trim() == version)
            {
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // unreadable: going over them once more changes nothing
        }

        OneAtATime.Wait();
        try
        {
            if (IsConnected && !Run("-Refresh"))
            {
                return;   // tried again at the next start
            }
        }
        finally
        {
            OneAtATime.Release();
        }

        try
        {
            File.WriteAllText(RefreshedFile, version);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // worst case it runs again at the next start
        }
    }

    /// <summary>
    /// The person's choice, for the installer: a reinstall used to tick "connect" again and undo a disconnect made in settings
    /// (review 10-03). HKCU\Software\IsleBar\HooksOff = 1 hides that setup option.
    /// </summary>
    private static void RememberChoice(bool connect)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\IsleBar");
            key.SetValue("HooksOff", connect ? 0 : 1, Microsoft.Win32.RegistryValueKind.DWord);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            AppLog.Write("hooks: could not remember the choice — " + ex.Message);
        }
    }

    private static bool Run(string mode, string? agent = null)
    {
        if (!File.Exists(AppPaths.HooksScript))
        {
            AppLog.Write("hooks: script missing at " + AppPaths.HooksScript);
            return false;
        }

        try
        {
            var start = new System.Diagnostics.ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var arg in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", AppPaths.HooksScript,
                                        mode, "-Exe", AppPaths.CliPath })
            {
                start.ArgumentList.Add(arg);
            }

            if (agent is not null)
            {
                start.ArgumentList.Add("-Agent");
                start.ArgumentList.Add(agent);
            }

            using var process = System.Diagnostics.Process.Start(start)!;
            // read both streams at once (one after the other can deadlock when the other fills up) and really stop at 30 s
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30000))
            {
                process.Kill(entireProcessTree: true);
                AppLog.Write("hooks: the script took too long and was stopped");
                return false;
            }

            var output = stdout.Result + stderr.Result;
            AppLog.Write($"hooks: {mode}{(agent is null ? "" : " " + agent)} → exit {process.ExitCode} {output.Trim()}");
            return process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            AppLog.Write("hooks: could not run the script — " + ex.Message);
            return false;
        }
    }
}
