namespace IsleBar.Core.Ui;

/// <summary>What to do with a finished read (<see cref="ReadRetryPolicy.Complete"/>).</summary>
public enum ReadRetryOutcome
{
    /// <summary>Not the read awaited (older generation, or already completed): drop it, success or not.</summary>
    Stale,

    /// <summary>Use the result.</summary>
    Succeeded,

    /// <summary>Failed: wait <see cref="ReadRetryStep.Delay"/>, then ask <see cref="ReadRetryPolicy.TryResume"/>.</summary>
    Retry,

    /// <summary>Failed with no retries left: nothing more until a new generation, or a trigger after the cooldown.</summary>
    GaveUp,
}

/// <summary>A finished read's outcome, the wait before the next try and the failures so far in this burst.</summary>
public readonly record struct ReadRetryStep(ReadRetryOutcome Outcome, TimeSpan Delay, int Failures);

/// <summary>
/// Paces reads of something that may not be readable yet, like a Store app's logo right after sign-in: one read at a time,
/// a bounded burst of retries with growing delays after a failure, and a cooldown before an outside trigger may start
/// another burst — a missing file costs a few reads, never one per tick. <see cref="Begin"/> and <see cref="Reset"/> start a
/// new generation, which makes older reads stale. The caller passes a monotonic time; not thread-safe (use one thread).
/// </summary>
public sealed class ReadRetryPolicy
{
    private enum Phase
    {
        Idle,
        Reading,
        Waiting,
    }

    private readonly TimeSpan[] _delays;
    private readonly TimeSpan _cooldown;
    private Phase _phase;
    private int _failures;
    private TimeSpan? _gaveUpAt;

    /// <param name="delays">The wait before each retry; a burst is one read plus one retry per delay.</param>
    /// <param name="cooldown">After a burst gives up, how long <see cref="TryTrigger"/> starts nothing.</param>
    public ReadRetryPolicy(IEnumerable<TimeSpan> delays, TimeSpan cooldown)
    {
        ArgumentNullException.ThrowIfNull(delays);
        ArgumentOutOfRangeException.ThrowIfLessThan(cooldown, TimeSpan.Zero);
        _delays = delays.ToArray();
        if (Array.Exists(_delays, delay => delay < TimeSpan.Zero))
        {
            throw new ArgumentOutOfRangeException(nameof(delays), "A retry delay can't be negative.");
        }

        _cooldown = cooldown;
    }

    /// <summary>The current generation: a completion or resume for another one is stale.</summary>
    public int Generation { get; private set; }

    /// <summary>A read is running or a retry is waiting, so a trigger starts nothing.</summary>
    public bool IsBusy => _phase != Phase.Idle;

    /// <summary>Starts a new generation and its burst at once, whatever came before (e.g. a new theme): read now for the returned generation.</summary>
    public int Begin()
    {
        Generation++;
        _phase = Phase.Reading;
        _failures = 0;
        _gaveUpAt = null;
        return Generation;
    }

    /// <summary>Starts a new generation without a read (e.g. the asset now comes from elsewhere): older reads become stale.</summary>
    public void Reset()
    {
        Generation++;
        _phase = Phase.Idle;
        _failures = 0;
        _gaveUpAt = null;
    }

    /// <summary>
    /// An outside reason to read again; the caller has checked the asset is still missing. True when it should read now for
    /// <see cref="Generation"/>: nothing runs or waits, and the cooldown after a burst that gave up has passed.
    /// </summary>
    public bool TryTrigger(TimeSpan now)
    {
        if (_phase != Phase.Idle || (_gaveUpAt is { } gaveUpAt && now - gaveUpAt < _cooldown))
        {
            return false;
        }

        _phase = Phase.Reading;
        _failures = 0;
        return true;
    }

    /// <summary>A read for <paramref name="generation"/> has finished.</summary>
    public ReadRetryStep Complete(int generation, bool success, TimeSpan now)
    {
        if (generation != Generation || _phase != Phase.Reading)
        {
            return new(ReadRetryOutcome.Stale, TimeSpan.Zero, 0);
        }

        if (success)
        {
            _phase = Phase.Idle;
            _failures = 0;
            _gaveUpAt = null;
            return new(ReadRetryOutcome.Succeeded, TimeSpan.Zero, 0);
        }

        _failures++;
        if (_failures <= _delays.Length)
        {
            _phase = Phase.Waiting;
            return new(ReadRetryOutcome.Retry, _delays[_failures - 1], _failures);
        }

        _phase = Phase.Idle;
        _gaveUpAt = now;
        return new(ReadRetryOutcome.GaveUp, TimeSpan.Zero, _failures);
    }

    /// <summary>A retry's wait is over. True when the caller should read again now; false when a newer generation took over.</summary>
    public bool TryResume(int generation)
    {
        if (generation != Generation || _phase != Phase.Waiting)
        {
            return false;
        }

        _phase = Phase.Reading;
        return true;
    }
}
