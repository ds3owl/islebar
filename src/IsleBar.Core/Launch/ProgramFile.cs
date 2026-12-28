namespace IsleBar.Core.Launch;

/// <summary>
/// Whether a file named .exe is a program at all. Windows answers the start of one that is not with a message box of its own
/// ("Unsupported 16-bit application"), which waits for a click — also when the start was a hidden one in the background. npm 12
/// leaves such a file where Claude Code's program should be when it does not run the package's install step (on-screen check 12-26).
/// </summary>
public static class ProgramFile
{
    /// <param name="path">The file to start.</param>
    /// <param name="readStart">Reads the first bytes of a file: as many as asked for, or fewer if it is shorter.</param>
    /// <returns>
    /// False only for a file named .exe whose first two bytes were read and are not those of a Windows program. One that can't be
    /// read (an app execution alias cannot be opened), or gives nothing, counts as a program: starting it says what is wrong.
    /// </returns>
    public static bool CanStart(string path, Func<string, int, byte[]> readStart)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(readStart);
        if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        byte[] start;
        try
        {
            start = readStart(path, 2);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return true;
        }

        return start.Length < 2 || (start[0] == (byte)'M' && start[1] == (byte)'Z');
    }
}
