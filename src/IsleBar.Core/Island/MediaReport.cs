namespace IsleBar.Core.Island;

/// <summary>Where a track is: its span, the position the player last reported, and when it reported it.</summary>
public sealed record MediaPosition(TimeSpan Start, TimeSpan End, TimeSpan Position, DateTimeOffset UpdatedAt)
{
    /// <summary>
    /// Length and progress in milliseconds for the bar, or null for a track without a length. Players report the position only now
    /// and then, so while playing the time since that report is added.
    /// </summary>
    public (long Total, long Done)? At(DateTimeOffset now, bool playing)
    {
        var length = End - Start;
        if (length <= TimeSpan.Zero)
        {
            return null;
        }

        var position = Position - Start;
        if (playing)
        {
            position += now - UpdatedAt;
        }

        return ((long)length.TotalMilliseconds, (long)Math.Clamp(position.TotalMilliseconds, 0, length.TotalMilliseconds));
    }

    /// <summary>The same place in the track, as of <paramref name="now"/>. A report too old to count on (the track would be over) stays as it is.</summary>
    public MediaPosition Carried(DateTimeOffset now, bool wasPlaying)
    {
        var reached = wasPlaying ? Position + (now - UpdatedAt) : Position;
        return reached < Position || reached > End ? this : this with { Position = reached, UpdatedAt = now };
    }
}

/// <summary>
/// The last thing one media session said about itself. Written from Windows' event threads, read by the watcher's loop.
/// A value from an event always wins over one read by hand (<see cref="Offer"/>), which may be older by the time it is stored.
/// </summary>
public sealed class MediaReport
{
    private sealed record Status(bool Playing);

    private Status? _status;
    private MediaPosition? _position;

    /// <summary>Whether the session said anything about its playback yet.</summary>
    public bool Known => Volatile.Read(ref _status) is not null;

    public bool Playing => Volatile.Read(ref _status)?.Playing ?? false;

    public MediaPosition? Position => Volatile.Read(ref _position);

    /// <summary>
    /// Playing or paused, from the player's own event. Its position comes in an event of its own, a moment later or (some players)
    /// not at all: until then the line jumped back to the last report on a pause, and ahead by the length of the pause on
    /// resuming (12-23). So the place reached is kept; a position that comes in meanwhile wins.
    /// </summary>
    public void SetPlaying(bool playing, DateTimeOffset? now = null)
    {
        var before = Volatile.Read(ref _status);
        if (before is not null && before.Playing != playing && Volatile.Read(ref _position) is { } position)
        {
            Interlocked.CompareExchange(ref _position, position.Carried(now ?? DateTimeOffset.UtcNow, before.Playing), position);
        }

        Volatile.Write(ref _status, new Status(playing));
    }

    public void SetPosition(MediaPosition position) => Volatile.Write(ref _position, position);

    /// <summary>Fills in what no event has reported yet.</summary>
    public void Offer(bool? playing, MediaPosition? position)
    {
        if (playing is { } p)
        {
            Interlocked.CompareExchange(ref _status, new Status(p), null);
        }

        if (position is not null)
        {
            Interlocked.CompareExchange(ref _position, position, null);
        }
    }

    /// <summary>Takes over what the same player's previous session object knew (Windows makes new ones when any player comes or goes).</summary>
    public void Offer(MediaReport previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        Offer(previous.Known ? previous.Playing : null, previous.Position);
    }
}
