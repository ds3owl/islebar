using System.Text;

namespace IsleBar.Core.Launch;

/// <summary>
/// Builds a Windows command line by hand, for the one place that calls CreateProcess directly (the Store build's supervisor,
/// which needs a process attribute <see cref="System.Diagnostics.Process"/> can't pass). Same rules the C runtime and .NET use to
/// split it back, so every argument arrives exactly as given.
/// </summary>
public static class CommandLine
{
    /// <summary>Appends one argument, quoted only when it has to be.</summary>
    public static void Append(StringBuilder line, string arg)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(arg);
        if (arg.Length > 0 && arg.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0)
        {
            line.Append(arg);
            return;
        }

        line.Append('"');
        var backslashes = 0;
        foreach (var c in arg)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            line.Append('\\', c == '"' ? backslashes * 2 + 1 : backslashes);
            backslashes = 0;
            line.Append(c);
        }

        line.Append('\\', backslashes * 2);
        line.Append('"');
    }

    /// <summary>
    /// Splits a command typed in settings (an agent the person added) into arguments: spaces separate, double quotes group
    /// (<c>"C:\Program Files\x\x.exe" run {prompt}</c>). The Windows rules (as CommandLineToArgvW): backslashes stay as they are —
    /// paths — except before a quote, where <c>\"</c> is a quote inside the argument (<c>--config "{\"mode\":\"plan\"}"</c> lost its
    /// quotes — review 12-02) and each pair of backslashes is one.
    /// </summary>
    public static IReadOnlyList<string> Split(string? text)
    {
        var args = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        var any = false;
        var slashes = 0;
        foreach (var c in text ?? string.Empty)
        {
            if (c == '\\')
            {
                slashes++;
                any = true;
                continue;
            }

            if (c == '"')
            {
                current.Append('\\', slashes / 2);
                any = true;
                if (slashes % 2 == 1)
                {
                    current.Append('"');   // \" — a quote in the argument
                }
                else
                {
                    quoted = !quoted;
                }

                slashes = 0;
                continue;
            }

            current.Append('\\', slashes);
            slashes = 0;
            if (!quoted && char.IsWhiteSpace(c))
            {
                if (any)
                {
                    args.Add(current.ToString());
                    current.Clear();
                    any = false;
                }
            }
            else
            {
                current.Append(c);
                any = true;
            }
        }

        current.Append('\\', slashes);
        if (any)
        {
            args.Add(current.ToString());
        }

        return args;
    }

    /// <summary>The whole command line for <paramref name="args"/>, separated by single spaces.</summary>
    public static string Join(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var line = new StringBuilder();
        foreach (var arg in args)
        {
            if (line.Length > 0)
            {
                line.Append(' ');
            }

            Append(line, arg);
        }

        return line.ToString();
    }
}
