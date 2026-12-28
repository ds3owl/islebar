using IsleBar.Core.Launch;
using Xunit;

namespace IsleBar.Core.Tests;

public class ProgramFileTests
{
    private static Func<string, int, byte[]> Holds(params byte[] bytes) => (_, count) => bytes.Length > count ? bytes[..count] : bytes;

    [Fact]
    public void A_program_can_be_started()
    {
        Assert.True(ProgramFile.CanStart(@"C:\tools\claude.exe", Holds((byte)'M', (byte)'Z', 0x90, 0x00)));
        Assert.True(ProgramFile.CanStart(@"C:\tools\CLAUDE.EXE", Holds((byte)'M', (byte)'Z')));
    }

    [Fact]
    public void A_text_file_named_exe_is_not_started()
    {
        // what npm 12 leaves in the place of Claude Code's program when it does not run the package's install step
        var stub = System.Text.Encoding.UTF8.GetBytes("echo \"Error: native binary not installed.\" >&2\nexit 1\n");
        Assert.False(ProgramFile.CanStart(@"C:\npm\node_modules\@anthropic-ai\claude-code\bin\claude.exe", Holds(stub)));
        Assert.False(ProgramFile.CanStart(@"C:\tools\tool.exe", Holds((byte)'Z', (byte)'M')));
    }

    [Fact]
    public void Only_a_file_named_exe_is_looked_at()
    {
        static byte[] Never(string path, int count) => throw new InvalidOperationException("read " + path);
        Assert.True(ProgramFile.CanStart(@"C:\Program Files\nodejs\node", Never));
        Assert.True(ProgramFile.CanStart(@"C:\tools\run.cmd", Never));
        Assert.True(ProgramFile.CanStart(@"C:\tools\run.com", Never));
    }

    [Fact]
    public void A_file_that_gives_nothing_or_cannot_be_read_is_left_to_Windows()
    {
        // an app execution alias (…\WindowsApps\codex.exe) cannot be opened for reading; an empty file gives nothing
        Assert.True(ProgramFile.CanStart(@"C:\Users\x\AppData\Local\Microsoft\WindowsApps\codex.exe", (_, _) => throw new IOException("cannot be accessed")));
        Assert.True(ProgramFile.CanStart(@"C:\tools\empty.exe", Holds()));
        Assert.True(ProgramFile.CanStart(@"C:\tools\one.exe", Holds((byte)'M')));
        Assert.True(ProgramFile.CanStart(@"C:\tools\locked.exe", (_, _) => throw new IOException("in use")));
        Assert.True(ProgramFile.CanStart(@"C:\tools\denied.exe", (_, _) => throw new UnauthorizedAccessException()));
    }
}
