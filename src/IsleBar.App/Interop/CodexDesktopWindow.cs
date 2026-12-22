using System.Diagnostics;
using System.Runtime.InteropServices;
using IsleBar.Core.Island;

namespace IsleBar.App.Interop;

/// <summary>The desktop app's server has no terminal. Watch only the window of the app that owns that server.</summary>
internal static class CodexDesktopWindow
{
    public static IntPtr Find(int serverPid)
    {
        try
        {
            using var server = Process.GetProcessById(serverPid);
            if (server.MainModule?.FileName is not { } exe
                || !exe.EndsWith(@"\resources\codex.exe", StringComparison.OrdinalIgnoreCase)
                || Path.GetDirectoryName(Path.GetDirectoryName(exe)) is not { } app)
            {
                return IntPtr.Zero;
            }

            // The Windows app is named ChatGPT.exe in current packages and Codex.exe in earlier ones.
            foreach (var name in new[] { "ChatGPT", "Codex" })
            {
                var candidates = Process.GetProcessesByName(name);
                try
                {
                    foreach (var candidate in candidates)
                    {
                        var window = candidate.MainWindowHandle;
                        if (window != IntPtr.Zero && candidate.SessionId == server.SessionId
                            && string.Equals(candidate.MainModule?.FileName, Path.Combine(app, name + ".exe"), StringComparison.OrdinalIgnoreCase))
                        {
                            return window;
                        }
                    }
                }
                finally
                {
                    foreach (var candidate in candidates)
                    {
                        candidate.Dispose();
                    }
                }
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Exited or inaccessible.
        }

        return IntPtr.Zero;
    }

    // A last route is app-wide. With multiple visible app windows it cannot identify the one the person used.
    private static bool SingleForegroundWindow(IntPtr window)
    {
        if (window == IntPtr.Zero || NativeMethods.GetForegroundWindow() != window || GetWindowThreadProcessId(window, out var pid) == 0)
        {
            return false;
        }

        return EnumWindows((other, _) => other == window || !IsWindowVisible(other)
            || GetWindowThreadProcessId(other, out var otherPid) == 0 || otherPid != pid
            || GetWindow(other, 4 /* GW_OWNER */) != IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Off the UI and input threads. Read just one navigation preference in read-only mode, never a chat.</summary>
    internal static Guid? ReadRoute(string database)
    {
        if (Sqlite.sqlite3_open_v2(database, out var db, Sqlite.OpenReadOnly, IntPtr.Zero) != 0)
        {
            Sqlite.sqlite3_close(db);
            return null;
        }

        try
        {
            const string sql = "SELECT value FROM settings WHERE key='desktop-last-route-v1' LIMIT 2";
            if (Sqlite.sqlite3_prepare16_v2(db, sql, -1, out var statement, IntPtr.Zero) != 0)
            {
                return null;
            }

            try
            {
                if (Sqlite.sqlite3_step(statement) != Sqlite.Row)
                {
                    return null;
                }

                var id = CodexDesktop.ParseRoute(Sqlite.Text(statement, 0));
                // A second account, a lock or an incomplete read: keep the completions.
                return Sqlite.sqlite3_step(statement) == 101 /* SQLITE_DONE */ ? id : null;
            }
            finally
            {
                Sqlite.sqlite3_finalize(statement);
            }
        }
        finally
        {
            Sqlite.sqlite3_close(db);
        }
    }

    public static Guid? ActiveThread(IntPtr window, int serverPid)
    {
        if (!SingleForegroundWindow(window) || Find(serverPid) != window)
        {
            return null;
        }

        var home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        var database = Path.Combine(home, ".codex-global-state.sqlite");
        if (!Directory.Exists(home) || File.GetAttributes(home).HasFlag(FileAttributes.ReparsePoint)
            || !File.Exists(database) || File.GetAttributes(database).HasFlag(FileAttributes.ReparsePoint))
        {
            return null;
        }

        return ReadRoute(database);
    }

    private delegate bool EnumWindowProc(IntPtr window, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowProc callback, IntPtr data);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr window, uint command);
}
