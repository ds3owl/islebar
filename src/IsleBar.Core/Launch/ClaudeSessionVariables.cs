namespace IsleBar.Core.Launch;

/// <summary>
/// The variables a Claude Code session gives to everything it starts. If the bar was launched from inside one, it has them too, and a
/// Claude Code started from it took itself for a part of that session: its history wasn't saved ("inherited CLAUDE_CODE_CHILD_SESSION
/// marker", measured on PC 09-29).
/// </summary>
public static class ClaudeSessionVariables
{
    /// <summary>
    /// Takes them out of the environment of a program that is about to be started. A variable the person set themselves (user or system
    /// environment: CLAUDE_CODE_GIT_BASH_PATH, Bedrock / Vertex switches, ...) is theirs and stays; the bar used to drop those too, and
    /// claude failed only when started from it (review 10-03).
    /// </summary>
    public static void Remove(IDictionary<string, string?> environment)
        => Remove(environment, name => Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User) is not null
                                       || Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine) is not null);

    /// <param name="setByThePerson">Whether the person set the variable of this name themselves.</param>
    public static void Remove(IDictionary<string, string?> environment, Func<string, bool> setByThePerson)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(setByThePerson);
        foreach (var name in environment.Keys
                     .Where(k => (k.StartsWith("CLAUDECODE", StringComparison.OrdinalIgnoreCase)
                                  || k.StartsWith("CLAUDE_CODE_", StringComparison.OrdinalIgnoreCase)
                                  || k is "CLAUDE_PID" or "CLAUDE_EFFORT")
                                 && !setByThePerson(k))
                     .ToList())
        {
            environment.Remove(name);
        }
    }
}
