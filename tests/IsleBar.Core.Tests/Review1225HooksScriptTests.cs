using System.Diagnostics;
using System.Text.Json.Nodes;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>installer/hooks.ps1 — regressions found in the review of 2026-12-25. Every path points into a temp folder.</summary>
public sealed class Review1225HooksScriptTests : IDisposable
{
    private const string Setup = @"C:\Users\me\AppData\Local\IsleBar\bin\islebar.exe";
    private const string Store = @"C:\Users\me\AppData\Local\Microsoft\WindowsApps\islebar.exe";
    private readonly TempDir _home = new();

    public Review1225HooksScriptTests()
    {
        foreach (var folder in (string[])[".claude", ".codex", ".gemini"])
        {
            Directory.CreateDirectory(Path.Combine(_home.Path, folder));
        }
    }

    public void Dispose() => _home.Dispose();

    private string Claude => Path.Combine(_home.Path, ".claude", "settings.json");

    private string Toml => Path.Combine(_home.Path, ".codex", "config.toml");

    private int Run(string exe, bool gitBash, params string[] what)
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(at!.FullName, "installer", "hooks.ps1")))
        {
            at = at.Parent;
        }

        var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        foreach (var arg in (string[])["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(at.FullName, "installer", "hooks.ps1"), .. what,
                     "-Exe", exe, "-SettingsPath", Claude, "-CodexConfig", Toml, "-GeminiHome", Path.Combine(_home.Path, ".gemini")])
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment["CLAUDE_CODE_GIT_BASH_PATH"] = gitBash ? Environment.ProcessPath! : Path.Combine(_home.Path, "no-bash.exe");
        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode;
    }

    /// <summary>Event → the commands of its hooks.</summary>
    private Dictionary<string, string[]> Commands()
        => JsonNode.Parse(File.ReadAllText(Claude))!["hooks"]!.AsObject().ToDictionary(e => e.Key,
            e => e.Value!.AsArray().SelectMany(g => g!["hooks"]!.AsArray()).Select(h => (string)h!["command"]!).ToArray());

    [Fact]
    public void An_update_corrects_its_own_hooks_and_adds_none()
    {
        var quoted = '"' + Setup + "\" hook";   // what 0.3.0 wrote: PowerShell refuses it
        var store = Store.Replace('\\', '/') + " hook";
        File.WriteAllText(Claude, new JsonObject
        {
            ["hooks"] = new JsonObject
            {
                ["Stop"] = Group(quoted),
                ["Notification"] = Group(store),
                ["SessionEnd"] = Group(quoted + " && echo mine"),
            },
        }.ToJsonString());

        Assert.Equal(0, Run(Setup, false, "-Refresh"));
        var now = Commands();
        Assert.Equal(3, now.Count);
        Assert.Equal(Setup.Replace('\\', '/') + " hook", Assert.Single(now["Stop"]));
        Assert.Equal(store, Assert.Single(now["Notification"]));                       // the other build's
        Assert.Equal(quoted + " && echo mine", Assert.Single(now["SessionEnd"]));      // the person's own
        Assert.DoesNotContain("statusLine", File.ReadAllText(Claude));    // taken out by the person: stays out
        Assert.False(File.Exists(Path.Combine(_home.Path, ".codex", "hooks.json")));

        static JsonArray Group(string command)
            => new(new JsonObject { ["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = command }) });
    }

    [Theory]
    [InlineData("-Refresh")]
    [InlineData("-Revert")]
    public void A_file_without_our_hooks_is_not_written(string mode)
    {
        const string text = "{ \"model\" : \"opus\" }\n";
        File.WriteAllText(Claude, text);
        Assert.Equal(0, Run(Setup, true, mode));
        Assert.Equal(text, File.ReadAllText(Claude));
    }

    [Theory]
    [InlineData(@"C:\Users\A & B\AppData\Local\IsleBar\bin\islebar.exe", true, "\"{0}\" hook")]
    [InlineData(@"C:\Users\A & B\AppData\Local\IsleBar\bin\islebar.exe", false, "& \"{0}\" hook")]
    [InlineData(@"C:\Users\$ue\AppData\Local\IsleBar\bin\islebar.exe", true, "'{0}' hook")]
    [InlineData(@"C:\Users\$ue\AppData\Local\IsleBar\bin\islebar.exe", false, "& '{0}' hook")]
    // a typographic apostrophe: PowerShell takes it for a quote, so the path is no longer written bare (review 12-26)
    [InlineData("C:\\Users\\O\u2019Neil\\AppData\\Local\\IsleBar\\bin\\islebar.exe", true, "\"{0}\" hook")]
    [InlineData("C:\\Users\\O\u2019Neil\\AppData\\Local\\IsleBar\\bin\\islebar.exe", false, "& \"{0}\" hook")]
    // with a $ as well the path goes in single quotes, where PowerShell wants that apostrophe twice: still recognised as ours
    [InlineData("C:\\Users\\O\u2019N$il\\AppData\\Local\\IsleBar\\bin\\islebar.exe", true, "'{0}' hook")]
    [InlineData("C:\\Users\\O\u2019N$il\\AppData\\Local\\IsleBar\\bin\\islebar.exe", false,
        "& 'C:\\Users\\O\u2019\u2019N$il\\AppData\\Local\\IsleBar\\bin\\islebar.exe' hook")]
    public void A_user_name_with_a_special_character_connects_once_and_disconnects(string exe, bool gitBash, string command)
    {
        Assert.Equal(0, Run(exe, gitBash, "-Apply"));
        Assert.Equal(0, Run(exe, gitBash, "-Apply"));
        Assert.All(Commands().Values, c => Assert.Equal(command.Replace("{0}", exe, StringComparison.Ordinal), Assert.Single(c)));

        Assert.Equal(0, Run(exe, gitBash, "-Revert", "-OnlyThisExe"));
        Assert.DoesNotContain("islebar", File.ReadAllText(Claude));
        Assert.False(File.Exists(Path.Combine(_home.Path, ".codex", "hooks.json")));
    }

    [Theory]
    [InlineData("notify = [\"{0}\", \"hook\"]", true)]
    [InlineData("notify = [\"{0}\", \"hook\", \"--agent\", \"codex\"]", true)]
    [InlineData("notify = [\"wrap.exe\", \"{0}\", \"hook\"]", false)]
    [InlineData("notify = [\"{0}\", \"hook\", \"--then\", \"ding.exe\"]", false)]
    public void Only_the_notify_line_we_wrote_is_removed(string line, bool removed)
    {
        line = line.Replace("{0}", Setup.Replace(@"\", @"\\"), StringComparison.Ordinal);
        File.WriteAllText(Toml, "# 설정\n" + line + "\nmodel = \"x\"\n");
        Assert.Equal(0, Run(Setup, true, "-Revert"));
        Assert.Equal("# 설정\n" + (removed ? "" : line + "\n") + "model = \"x\"\n", File.ReadAllText(Toml));
    }

    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    [InlineData("antigravity")]
    public void Connecting_one_agent_leaves_the_others_files_alone(string agent)
    {
        // connected once, and then the person took a hook or the status line out again (each file also has a layout of its own)
        var exe = Setup.Replace(@"\", @"\\");
        var gemini = Directory.CreateDirectory(Path.Combine(_home.Path, ".gemini", "config")).FullName;
        var files = new Dictionary<string, (string Agent, string Text)>
        {
            [Claude] = ("claude", "{ \"hooks\" : { \"Stop\": [ { \"hooks\": [ { \"type\": \"command\", \"command\": \"" + Setup.Replace('\\', '/') + " hook\" } ] } ] } }\n"),
            [Path.Combine(_home.Path, ".codex", "hooks.json")] = ("codex", "{ \"hooks\" : { \"Stop\": [] } }\n"),
            [Toml] = ("codex", $"notify = [\"{exe}\", \"hook\"]\n"),
            [Path.Combine(gemini, "hooks.json")] = ("antigravity", "{ \"mine\" : { \"Stop\": [] } }\n"),
        };
        foreach (var (file, (_, text)) in files)
        {
            File.WriteAllText(file, text);
        }

        Assert.Equal(0, Run(Setup, true, "-Apply", "-Agent", agent));
        foreach (var (file, (owner, text)) in files)
        {
            if (owner == agent)
            {
                Assert.NotEqual(text, File.ReadAllText(file));
            }
            else
            {
                Assert.Equal(System.Text.Encoding.UTF8.GetBytes(text), File.ReadAllBytes(file));
            }
        }

        // nothing next to them either (a backup is Claude's own)
        Assert.Equal(files.Count + (agent == "claude" ? 1 : 0), Directory.GetFiles(_home.Path, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public void A_settings_file_that_cannot_be_replaced_stays_as_it_was()
    {
        File.WriteAllText(Claude, "{\"model\":\"opus\"}");
        using (new FileStream(Claude, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(1, Run(Setup, true, "-Apply"));
        }

        Assert.Equal("{\"model\":\"opus\"}", File.ReadAllText(Claude));
        Assert.DoesNotContain(Directory.GetFiles(Path.GetDirectoryName(Claude)!), f => f.Contains("islebar-tmp", StringComparison.Ordinal));
        Assert.True(File.Exists(Path.Combine(_home.Path, ".codex", "hooks.json")));   // the others are connected all the same
    }
}
