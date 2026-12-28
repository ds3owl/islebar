using IsleBar.App.Supervisor;
using Microsoft.UI.Xaml;

namespace IsleBar.App;

/// <summary>
/// Writes the entry point by hand — unlike the one WinUI generates, it <b>must be able to return an exit code</b>
/// so the supervising launcher knows "why it ended" (0 user quit · 3 error · 4 restart requested · 5 already running).
///
/// The csproj's <c>DISABLE_XAML_GENERATED_MAIN</c> turns off the XAML-generated Main (confirmed in PC build 09-29).
/// </summary>
public static partial class Program
{
    [System.Runtime.InteropServices.LibraryImport("kernel32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool FreeConsole();

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    /// <summary>Nonzero while this session is signing out or shutting down.</summary>
    private const int SmShuttingDown = 0x2000;

    /// <summary>Marker the supervising launcher adds when starting the search box (child).</summary>
    private const string ChildFlag = "--child";

    /// <summary>When the bar before this one ended (Unix seconds), told to the next one: a timer that ran out in between hasn't rung.</summary>
    internal const string LeftAt = "ISLEBAR_LEFT_AT";

    /// <summary>Set by IsleBar started while a supervisor is already there: one that waits after a crash then brings the bar up now.</summary>
    private const string StartNowEvent = @"Local\islebar_supervisor_start_ds3owl";

    [STAThread]
    public static int Main(string[] args)
    {
        // Launched via dotnet.exe (a console program) during development, we inherit a hidden console. Left as-is, claude
        // would also start inside that hidden console and its window would be invisible (measured on PC 09-29) → detach so a new terminal window opens.
        FreeConsole();

        // Started plainly, this becomes the supervising launcher: it starts the search box (child) and restarts it on theme change,
        // Explorer restart or unexpected death. It exits too when the user quits (0). (Same role as the Python version's claude_bar_run.pyw — 09-30)
        if (!args.Contains(ChildFlag))
        {
            return Supervise();
        }

        Microsoft.UI.Xaml.Application.Start(_p =>
        {
            var context = new Microsoft.UI.Dispatching.DispatcherQueueSynchronizationContext(
                Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());
            System.Threading.SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });

        return App.ExitCode;
    }

    private static int Supervise()
    {
        Mutex mutex;
        bool mine;
        try
        {
            mutex = new Mutex(initiallyOwned: true, @"Local\islebar_supervisor_ds3owl", out mine);
        }
        catch (UnauthorizedAccessException)
        {
            // a supervisor with other rights holds it (Setup run from an administrator terminal starts such a bar): it is
            // running. Read from the code, not reproduced: this start would have ended with an error (review 12-26).
            return ExitCodes.ForWindows(ExitCodes.AlreadyRunning);
        }

        if (!mine)
        {
            AskToStartNow();
            return ExitCodes.ForWindows(ExitCodes.AlreadyRunning);   // a supervising launcher already exists
        }

        // The supervisor's own start, end and death are logged too: when it stopped one night (11-03), nothing said why.
        Interop.TaskbarHost.Log($"supervisor: start (pid {Environment.ProcessId})");
        Environment.SetEnvironmentVariable(LeftAt, null);   // Setup, started by the bar for an update, hands its own on
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Interop.TaskbarHost.Log($"supervisor: FATAL {e.ExceptionObject}");
        try
        {
            using var startNow = new EventWaitHandle(false, EventResetMode.AutoReset, StartNowEvent);
            Interop.CrashReports.StartIfAllowed();
            var backoff = new IsleBar.Core.Supervisor.RelaunchBackoff();
            while (true)
            {
                var started = DateTime.UtcNow;
                int code;
                try
                {
                    if (Interop.AppPaths.IsPackaged)
                    {
                        // Store build: the bar keeps the package identity, but what it starts (Claude Code, Codex, apps from
                        // file search, links) runs outside the package and its private AppData / HKCU copy (see PackagedChild).
                        var info = ChildStartInfo();
                        code = Interop.PackagedChild.RunAndWait(info.FileName, [.. info.ArgumentList], info.WorkingDirectory);
                    }
                    else
                    {
                        using var child = System.Diagnostics.Process.Start(ChildStartInfo())!;
                        child.WaitForExit();
                        code = child.ExitCode;
                    }
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    code = ExitCodes.Abnormal;
                }

                if (code == ExitCodes.AlreadyRunning && AdoptRunningBar() is { } adopted)
                {
                    // A bar left without its supervisor (the supervisor was ended in Task Manager, an installer…) still runs: the
                    // new child found it and quit. Watch that one instead of giving up — it used to stay unsupervised, so its next
                    // restart request (theme, DPI, Explorer) ended it for good (review 10-03).
                    (code, started) = adopted;
                }

                Interop.TaskbarHost.Log($"supervisor: bar exited with code {code} (ran {(DateTime.UtcNow - started).TotalSeconds:0}s)");
                if (GetSystemMetrics(SmShuttingDown) != 0 || unchecked((uint)code) == 0xC000026B)
                {
                    // signing out: a relaunched bar only fails again (seen 10-26, three exits in three seconds)
                    Interop.TaskbarHost.Log("supervisor: the session is ending — not relaunching");
                    return code;
                }

                if (IsleBar.Core.Diagnostics.CrashText.IsNativeCrash(code))
                {
                    Interop.CrashReports.StartIfAllowed();   // the person may have opted in since the supervisor started
                    Interop.CrashReports.BarExited(code, DateTime.UtcNow - started);
                }
                if (!ExitCodes.ShouldRelaunch(code))
                {
                    Interop.TaskbarHost.Log($"supervisor: end (bar exit code {code})");
                    return ExitCodes.ForWindows(code);
                }

                var wait = backoff.After(code, DateTime.UtcNow - started);
                if (backoff.InCrashLoop)
                {
                    Interop.TaskbarHost.Log($"supervisor: the bar keeps dying at start — next try in {wait.TotalMinutes:0} min");
                    // With "notifications only on the bar" the bar silenced Windows' own pop-ups, and only the bar puts them
                    // back: while it cannot start, no app's message would show anywhere. The next bar that starts silences
                    // them again. (Nothing happens when nothing was silenced, and in the Store build, whose supervisor does
                    // not see the bar's files.)
                    SystemWatch.ToastBanners.Restore();
                }

                Environment.SetEnvironmentVariable(LeftAt, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
                // Not a plain sleep: starting IsleBar by hand during the wait (up to ten minutes) did nothing at all (review 12-25)
                if (startNow.WaitOne(wait) && wait > TimeSpan.Zero)
                {
                    Interop.TaskbarHost.Log("supervisor: IsleBar was started by hand — no more waiting");
                }
            }
        }
        finally
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
        }
    }

    /// <summary>Tells the supervisor already there that the person started IsleBar again (see <see cref="StartNowEvent"/>).</summary>
    private static void AskToStartNow()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(StartNowEvent, out var startNow))
            {
                using (startNow)
                {
                    startNow.Set();
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // a supervisor of another build or with other rights: it goes on by itself
        }
    }

    /// <summary>When a process started, for sorting; one whose start time can't be read (no access, or gone) comes first.</summary>
    private static DateTime StartedOrOldest(System.Diagnostics.Process process)
    {
        try
        {
            return process.StartTime;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return DateTime.MinValue;
        }
    }

    /// <summary>
    /// Waits for a bar process this supervisor didn't start (one left behind by an earlier supervisor) and returns its exit code and
    /// when it had started; null when there is none. Same executable, another process id — the supervisor mutex guarantees no other
    /// supervisor lives.
    /// </summary>
    private static (int Code, DateTime Started)? AdoptRunningBar()
    {
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        if (self.ProcessName.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return null;   // a development run under dotnet.exe: other dotnet processes aren't bars
        }

        // Oldest first: the bar that was left behind is older than any other start of IsleBar that is just giving up, and such a start
        // can take longer than the wait below on a busy PC. The order Windows lists processes in is not promised.
        foreach (var other in System.Diagnostics.Process.GetProcessesByName(self.ProcessName).OrderBy(StartedOrOldest))
        {
            using (other)
            {
                try
                {
                    if (other.Id == self.Id || other.HasExited
                        || !string.Equals(other.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;   // only this install's bar — not a Store / dev build of the same name
                    }
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    continue;   // gone meanwhile, or not ours to watch
                }

                var watchedFrom = DateTime.UtcNow;
                DateTime? started = null;
                int? code = null;
                var younger = false;
                try
                {
                    // Hold its handle before it ends: without one .NET has no exit code for a process it didn't start, ExitCode threw,
                    // and the bar just taken over never came back after its next restart (review 12-25).
                    _ = other.SafeHandle;
                    started = other.StartTime.ToUniversalTime();
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    Interop.TaskbarHost.Log($"supervisor: no handle on the bar that was already running — its exit code will be unknown ({ex.Message})");
                }

                try
                {
                    // Younger than this supervisor: another start of IsleBar that is just giving up. The bar itself looks younger only if
                    // the clock was set back after its start, and it doesn't end.
                    younger = !IsleBar.Core.Supervisor.ExitCodes.CanBeLeftBehind(started, self.StartTime.ToUniversalTime());
                    if (younger && other.WaitForExit(5000))
                    {
                        continue;
                    }

                    Interop.TaskbarHost.Log($"supervisor: watching the bar that was already running (pid {other.Id})");
                    other.WaitForExit();   // needs less access than the handle above, so it can still work without it
                    code = other.ExitCode;
                }
                catch (InvalidOperationException)
                {
                    // it ended, but why is unknown (no handle)
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    Interop.TaskbarHost.Log($"supervisor: can't watch that bar ({ex.Message})");
                    continue;
                }

                if (code == ExitCodes.AlreadyRunning || (younger && code == ExitCodes.UserQuit))
                {
                    // Not the bar either: one that found it running and quit, or a slow other start of IsleBar, which ends with 0 for
                    // whoever started it. If it was the bar after all and the person quit, nothing else is found and this ends too.
                    continue;
                }

                return (IsleBar.Core.Supervisor.ExitCodes.OfAdopted(code), started ?? watchedFrom);
            }
        }

        return null;
    }

    /// <summary>Relaunches ourselves as the child. If running under dotnet.exe (development), passes the DLL path.</summary>
    private static System.Diagnostics.ProcessStartInfo ChildStartInfo()
    {
        var host = Environment.ProcessPath!;
        var info = new System.Diagnostics.ProcessStartInfo(host)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        if (Path.GetFileNameWithoutExtension(host).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "IsleBar.App.dll"));
        }

        info.ArgumentList.Add(ChildFlag);
        return info;
    }
}
