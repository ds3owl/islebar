namespace IsleBar.Core.Island;

/// <summary>
/// One reader-and-writer at a time for a session's state. Hooks are processes of their own and Codex runs those of several agents
/// side by side: two questions asked in the same moment read the same state, and one of them was lost.
/// </summary>
public sealed class StateLock : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);   // a hook must never hold up the agent for long

    private readonly Mutex _mutex;
    private readonly bool _mine;

    private StateLock(Mutex mutex, bool mine) => (_mutex, _mine) = (mutex, mine);

    /// <summary>Waits for the session's turn. After two seconds it goes ahead without it. To be disposed on the same thread.</summary>
    public static StateLock Take(string id)
    {
        var mutex = new Mutex(initiallyOwned: false, @"Local\islebar_state_" + new string([.. id.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_')]));
        bool mine;
        try
        {
            mine = mutex.WaitOne(Patience);
        }
        catch (AbandonedMutexException)
        {
            mine = true;   // a hook was ended while it held it
        }

        return new StateLock(mutex, mine);
    }

    public void Dispose()
    {
        if (_mine)
        {
            _mutex.ReleaseMutex();
        }

        _mutex.Dispose();
    }
}
