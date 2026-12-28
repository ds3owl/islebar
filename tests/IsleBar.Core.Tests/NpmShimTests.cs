using IsleBar.Core.Launch;
using Xunit;

namespace IsleBar.Core.Tests;

public class NpmShimTests
{
    // what npm writes for a global CLI (codex.cmd, 10-03)
    private const string Wrapper = """
        @ECHO off
        GOTO start
        :find_dp0
        SET dp0=%~dp0
        EXIT /b
        :start
        SETLOCAL
        CALL :find_dp0

        IF EXIST "%dp0%\node.exe" (
          SET "_prog=%dp0%\node.exe"
        ) ELSE (
          SET "_prog=node"
          SET PATHEXT=%PATHEXT:;.JS;=;%
        )

        endLocal & goto #_undefined_# 2>NUL || title %COMSPEC% & "%_prog%"  "%dp0%\node_modules\@openai\codex\bin\codex.js" %*
        """;

    private const string Npm = @"C:\Users\me\AppData\Roaming\npm";

    [Fact]
    public void Node_on_path_and_the_script_replace_the_wrapper()
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Npm + @"\codex.cmd", Npm + @"\node_modules\@openai\codex\bin\codex.js", @"C:\Program Files\nodejs\node.exe",
        };
        var result = NpmShim.Unwrap(Npm + @"\codex.cmd", files.Contains, _ => Wrapper, @"C:\Windows;C:\Program Files\nodejs");
        Assert.Equal([@"C:\Program Files\nodejs\node.exe", Npm + @"\node_modules\@openai\codex\bin\codex.js"], result);
    }

    [Fact]
    public void A_node_beside_the_wrapper_comes_first()
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Npm + @"\codex.cmd", Npm + @"\node.exe", Npm + @"\node_modules\@openai\codex\bin\codex.js", @"C:\Program Files\nodejs\node.exe",
        };
        Assert.Equal(Npm + @"\node.exe", NpmShim.Unwrap(Npm + @"\codex.cmd", files.Contains, _ => Wrapper, @"C:\Program Files\nodejs")![0]);
    }

    [Fact]
    public void Npm6_and_pnpm_wrappers_use_tilde_dp0()
    {
        const string pnpm = "@SETLOCAL\r\n@IF EXIST \"%~dp0\\node.exe\" (\r\n  \"%~dp0\\node.exe\"  \"%~dp0\\global\\5\\node_modules\\@openai\\codex\\bin\\codex.js\" %*\r\n) ELSE (\r\n  node  \"%~dp0\\global\\5\\node_modules\\@openai\\codex\\bin\\codex.js\" %*\r\n)";
        const string Pnpm = @"C:\Users\me\AppData\Local\pnpm";
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Pnpm + @"\codex.cmd", Pnpm + @"\global\5\node_modules\@openai\codex\bin\codex.js", @"C:\Program Files\nodejs\node.exe",
        };
        Assert.Equal([@"C:\Program Files\nodejs\node.exe", Pnpm + @"\global\5\node_modules\@openai\codex\bin\codex.js"],
            NpmShim.Unwrap(Pnpm + @"\codex.cmd", files.Contains, _ => pnpm, @"C:\Program Files\nodejs"));
    }

    [Fact]
    public void A_wrapper_that_calls_another_wrapper_is_followed_once()
    {
        const string Yarn = @"C:\Users\me\AppData\Local\Yarn\bin";
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Yarn + @"\codex.cmd", Yarn + @"\..\Data\global\node_modules\.bin\codex.cmd",
            @"C:\Users\me\AppData\Local\Yarn\Data\global\node_modules\.bin\codex.cmd",
            @"C:\Users\me\AppData\Local\Yarn\Data\global\node_modules\@openai\codex\bin\codex.js", @"C:\nodejs\node.exe",
        };
        string Read(string p) => p.StartsWith(Yarn, StringComparison.OrdinalIgnoreCase)
            ? "@\"%~dp0\\..\\Data\\global\\node_modules\\.bin\\codex.cmd\" %*"
            : Wrapper.Replace(@"node_modules\@openai", @"..\@openai", StringComparison.Ordinal);
        Assert.Equal([@"C:\nodejs\node.exe", @"C:\Users\me\AppData\Local\Yarn\Data\global\node_modules\@openai\codex\bin\codex.js"],
            NpmShim.Unwrap(Yarn + @"\codex.cmd", files.Contains, Read, @"C:\nodejs"));
    }

    // what npm writes for a package that brings a program instead of a script (claude.cmd of Claude Code 2.1.358)
    private const string ProgramWrapper = "@ECHO off\r\nGOTO start\r\n:find_dp0\r\nSET dp0=%~dp0\r\nEXIT /b\r\n:start\r\nSETLOCAL\r\nCALL :find_dp0\r\n"
        + "\"%dp0%\\node_modules\\@anthropic-ai\\claude-code\\bin\\claude.exe\"   %*\r\n";

    [Fact]
    public void A_wrapper_of_a_program_gives_that_program()
    {
        const string program = Npm + @"\node_modules\@anthropic-ai\claude-code\bin\claude.exe";
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Npm + @"\claude.cmd", program };
        Assert.Equal([program], NpmShim.Unwrap(Npm + @"\claude.cmd", files.Contains, _ => ProgramWrapper, null));   // needs no node
        files.Add(Npm + @"\node.exe");
        Assert.Equal([program], NpmShim.Unwrap(Npm + @"\claude.cmd", files.Contains, _ => ProgramWrapper, @"C:\nodejs"));
        files.Remove(program);
        Assert.Null(NpmShim.Unwrap(Npm + @"\claude.cmd", files.Contains, _ => ProgramWrapper, @"C:\nodejs"));
    }

    [Fact]
    public void Line_ends_and_upper_case_do_not_matter_for_a_wrapper_of_a_program()
    {
        const string program = Npm + @"\node_modules\@anthropic-ai\claude-code\bin\claude.exe";
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Npm + @"\claude.cmd", program };
        string? Program(string text) => NpmShim.Unwrap(Npm + @"\claude.cmd", files.Contains, _ => text, null)?.Single();
        Assert.Equal(program, Program(ProgramWrapper.Replace("\r\n", "\n", StringComparison.Ordinal)));
        Assert.Equal(program, Program(ProgramWrapper.TrimEnd()));   // no line end after the last line
        Assert.Equal(program, Program(ProgramWrapper.Replace("claude.exe", "claude.EXE", StringComparison.Ordinal)), ignoreCase: true);
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void The_newest_npm_wrapper_of_a_script_gives_node_and_the_script(string lineEnd)
    {
        // cmd-shim sets PATHEXT in the last line now, and no longer in the branch without a node.exe beside the wrapper
        var text = string.Join(lineEnd, "@ECHO off", "GOTO start", ":find_dp0", "SET dp0=%~dp0", "EXIT /b", ":start", "SETLOCAL", "CALL :find_dp0", "",
            "IF EXIST \"%dp0%\\node.exe\" (", "  SET \"_prog=%dp0%\\node.exe\"", ") ELSE (", "  SET \"_prog=node\"", ")", "",
            "endLocal & goto #_undefined_# 2>NUL || title %COMSPEC% & set PATHEXT=%PATHEXT:;.JS;=;% & \"%_prog%\"  \"%dp0%\\node_modules\\@openai\\codex\\bin\\codex.js\" %*", "");
        const string script = Npm + @"\node_modules\@openai\codex\bin\codex.js";
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Npm + @"\codex.cmd", script, @"C:\nodejs\node.exe" };
        Assert.Equal([@"C:\nodejs\node.exe", script], NpmShim.Unwrap(Npm + @"\codex.cmd", files.Contains, _ => text, @"C:\nodejs"));
        files.Add(Npm + @"\node.exe");
        Assert.Equal([Npm + @"\node.exe", script], NpmShim.Unwrap(Npm + @"\codex.cmd", files.Contains, _ => text, @"C:\nodejs"));
    }

    [Fact]
    public void Pnpm_and_yarn_wrappers_of_a_program_give_it_too()
    {
        const string Pnpm = @"C:\Users\me\AppData\Local\pnpm";
        const string text = "@SETLOCAL\r\n@\"%~dp0\\global\\5\\node_modules\\@anthropic-ai\\claude-code\\bin\\claude.exe\"   %*\r\n";
        const string program = Pnpm + @"\global\5\node_modules\@anthropic-ai\claude-code\bin\claude.exe";
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Pnpm + @"\claude.cmd", program };
        Assert.Equal([program], NpmShim.Unwrap(Pnpm + @"\claude.cmd", files.Contains, _ => text, null));

        const string yarn = @"C:\Users\me\AppData\Local\Yarn\bin\claude.cmd";
        const string bin = @"C:\Users\me\AppData\Local\Yarn\Data\global\node_modules\.bin";
        files = new(StringComparer.OrdinalIgnoreCase) { yarn, bin + @"\claude.cmd", bin + @"\node_modules\@anthropic-ai\claude-code\bin\claude.exe" };
        Assert.Equal([bin + @"\node_modules\@anthropic-ai\claude-code\bin\claude.exe"], NpmShim.Unwrap(yarn, files.Contains,
            p => p == yarn ? "@\"%~dp0\\..\\Data\\global\\node_modules\\.bin\\claude.cmd\"   %*\r\n" : ProgramWrapper, null));
    }

    [Fact]
    public void A_program_that_runs_the_script_is_not_taken_for_the_target()
    {
        // every program is there; what the package brings is still the script
        foreach (var program in new[] { "node.exe", "bun.exe" })
        {
            var beside = Wrapper.Replace("node.exe", program, StringComparison.Ordinal);
            Assert.Equal(Npm + @"\node_modules\@openai\codex\bin\codex.js", NpmShim.Unwrap(Npm + @"\codex.cmd", _ => true, _ => beside, null)![1]);
        }

        var typeScript = Wrapper.Replace("node.exe", "bun.exe", StringComparison.Ordinal).Replace("codex.js", "codex.ts", StringComparison.Ordinal);
        Assert.Null(NpmShim.Unwrap(Npm + @"\codex.cmd", _ => true, _ => typeScript, null));   // as before: not a script node runs
    }

    [Fact]
    public void Not_a_wrapper_or_nothing_found_gives_null()
    {
        Assert.Null(NpmShim.Unwrap(@"C:\tools\codex.exe", _ => true, _ => Wrapper, null));                 // a real exe
        Assert.Null(NpmShim.Unwrap(Npm + @"\codex.cmd", p => p.EndsWith(".cmd"), _ => Wrapper, null));     // script missing
        Assert.Null(NpmShim.Unwrap(Npm + @"\codex.cmd", _ => true, _ => "@echo off\r\nsomething else %*", null));
        var noNode = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Npm + @"\codex.cmd", Npm + @"\node_modules\@openai\codex\bin\codex.js" };
        Assert.Null(NpmShim.Unwrap(Npm + @"\codex.cmd", noNode.Contains, _ => Wrapper, @"C:\Windows"));
    }
}
