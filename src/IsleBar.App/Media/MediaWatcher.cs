using IsleBar.Core.Island;
using Windows.Media.Control;

namespace IsleBar.App.Media;

/// <summary>
/// Turns what's playing now (Windows media controls — what Spotify and other music apps report; browsers are left out, see
/// <see cref="MediaSources"/>) into an island item. Nothing is written to disk; memory only.
/// Shown while playing, and for a moment after pausing (<see cref="PausedLinger"/>).
/// <para>
/// <b>GetPlaybackInfo and GetTimelineProperties are read inside the session's own change events, not whenever we like.</b> Windows
/// keeps the last value in a field that its update task releases and replaces without a lock, while these two calls read that field
/// without one (Windows.Media.MediaControl.dll 10.0.26100, read in the 12-09 crash dump). A call landing between the two gets an
/// object that is already freed, and the bar died seconds later when the garbage collector released it (Sentry ISLEBAR-B). The old
/// loop made these calls every second and again right after every change, just when the next update of the same burst is due. The
/// update task raises the event itself, after storing the value, and one session's updates run one after another, so a read in the
/// handler can't meet an update. Nothing is lost: between events both calls only return the stored value again.
/// </para>
/// </summary>
internal sealed class MediaWatcher : IDisposable
{
    /// <summary>While something shows: how often its position moves on (track and state changes come from events).</summary>
    private static readonly TimeSpan ShowingPoll = TimeSpan.FromSeconds(1);

    /// <summary>Nothing playing: only a backstop, events wake the loop.</summary>
    private static readonly TimeSpan IdlePoll = TimeSpan.FromSeconds(15);

    /// <summary>A player that just appeared reports its state within moments. Only one that stays silent this long is read by hand, once.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300);

    /// <summary>Title and artist are read again this often even without an event; it also notices a media service that went away.</summary>
    private static readonly TimeSpan PropertiesEvery = TimeSpan.FromSeconds(10);

    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _wake = new(0, 1);

    private readonly Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSessionManager, CurrentSessionChangedEventArgs> _onSession;
    private readonly Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSessionManager, SessionsChangedEventArgs> _onSessions;

    private GlobalSystemMediaTransportControlsSessionManager? _manager;

    private readonly object _gate = new();   // the followed list: changed by the loop, emptied by Dispose
    private List<Followed> _followed = [];
    private volatile Followed? _picked;
    private string? _currentAppId;
    private volatile bool _sessionsStale = true;
    private DateTimeOffset _sessionsAt = DateTimeOffset.MinValue;

    public MediaWatcher()
    {
        _onSession = (_, _) => SessionsMoved();
        _onSessions = (_, _) => SessionsMoved();
    }

    /// <summary>The music item to show now. Null if nothing is playing. Safe to read from any thread.</summary>
    public ActivityState? Current { get; private set; }

    /// <summary>The art and the track it belongs to, published as one object: set as two fields from the watcher's thread, the bar
    /// could read the new key with the old picture between them and keep the previous track's cover and colour (review 11-03).</summary>
    public Tuple<Windows.Storage.Streams.IRandomAccessStreamReference?, string?>? CurrentArtWithKey => _art;

    private volatile Tuple<Windows.Storage.Streams.IRandomAccessStreamReference?, string?>? _art;

    public void Start() => _ = Task.Run(LoopAsync);

    private void SessionsMoved()
    {
        _sessionsStale = true;
        SignalRefresh();
    }

    /// <summary>Wake the loop to re-read now (from a media event or a button press). Coalesced — extra signals collapse into one read.</summary>
    private void SignalRefresh()
    {
        try
        {
            _wake.Release();
        }
        catch (Exception ex) when (ex is SemaphoreFullException or ObjectDisposedException)
        {
            // already pending — one re-read covers it (or an event that came in while closing)
        }
    }

    private async Task LoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            var wait = IdlePoll;
            try
            {
                if (_manager is null)
                {
                    _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                    _manager.CurrentSessionChanged += _onSession;
                    _manager.SessionsChanged += _onSessions;
                    _sessionsStale = true;
                }

                if (_sessionsStale || DateTimeOffset.UtcNow - _sessionsAt >= IdlePoll)
                {
                    _sessionsStale = false;   // before reading: a change meanwhile asks for another round
                    FollowSessions(_manager);
                }

                var settling = ReadTheSilent();
                var picked = PickMusicSession();
                var read = await ReadAsync(picked);
                // Players briefly blank the track info at moments (track skip, info refresh) — each time the island turned off and on, and the scrolling title
                // jumped back to the start and looked stuck (measured on PC 09-30). Ignore blanks shorter than 3 s and keep the previous track.
                if (read is null && Current is not null && DateTimeOffset.UtcNow - _lastSeen < TimeSpan.FromSeconds(3))
                {
                    // keep the previous track
                }
                else
                {
                    Current = read;
                    if (read is not null)
                    {
                        _lastSeen = DateTimeOffset.UtcNow;
                    }
                }

                wait = settling ? Settle : Current is not null || picked?.Live.Report.Playing == true ? ShowingPoll : IdlePoll;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // any failure (a session closing mid-read throws all sorts): start over — an uncaught one ended this loop and left
                // the last track on the pill for good (review 10-03)
                Current = null;
                UnfollowAll();
                if (_manager is { } stale)
                {
                    try
                    {
                        // the old manager kept calling these after it was dropped, and every reconnect added another pair (review 10-03)
                        stale.CurrentSessionChanged -= _onSession;
                        stale.SessionsChanged -= _onSessions;
                    }
                    catch (Exception unhookEx) when (unhookEx is not OutOfMemoryException)
                    {
                    }
                }

                _manager = null;   // reconnect on the next wake
                wait = ShowingPoll;
            }

            try
            {
                await _wake.WaitAsync(wait, _stop.Token);   // wake on a media event, or look again after the interval
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
        }
    }

    /// <summary>What a session's event handlers write to. Kept apart from the session itself: a handler holding the session that
    /// holds the handler would never be collected.</summary>
    private sealed class LiveState
    {
        public MediaReport Report { get; } = new();

        public int PropertiesStale = 1;   // 0 or 1: the loop takes it and clears it in one step
    }

    /// <summary>One player's session and what we know of it. Everything but <see cref="Live"/> belongs to the loop.</summary>
    private sealed class Followed(GlobalSystemMediaTransportControlsSession session, string appId, LiveState live)
    {
        public GlobalSystemMediaTransportControlsSession Session { get; } = session;

        public string AppId { get; } = appId;

        public LiveState Live { get; } = live;

        public DateTimeOffset Since { get; } = DateTimeOffset.UtcNow;

        public required Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> OnPlayback { get; init; }

        public required Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, TimelinePropertiesChangedEventArgs> OnTimeline { get; init; }

        public required Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, MediaPropertiesChangedEventArgs> OnProperties { get; init; }

        public DateTimeOffset PropertiesAt { get; set; } = DateTimeOffset.MinValue;

        public string Title { get; set; } = string.Empty;

        public string Artist { get; set; } = string.Empty;

        public Tuple<Windows.Storage.Streams.IRandomAccessStreamReference?, string?>? Art { get; set; }

        /// <summary>Which change of the track info <see cref="Art"/> was read after, part of its key.</summary>
        public int ArtVersion { get; set; }
    }

    /// <summary>Counts the changes of track info, over all sessions: Windows makes new session objects, and one starting over could
    /// give an old number again.</summary>
    private int _artVersions;

    /// <summary>Matches the followed sessions to the ones Windows lists now (both lists are read under Windows' own lock). Browsers are left out.</summary>
    private void FollowSessions(GlobalSystemMediaTransportControlsSessionManager manager)
    {
        _sessionsAt = DateTimeOffset.UtcNow;
        _currentAppId = manager.GetCurrentSession()?.SourceAppUserModelId;
        var before = _followed;
        var after = new List<Followed>();
        foreach (var session in manager.GetSessions())
        {
            var appId = session.SourceAppUserModelId;
            if (MediaSources.IsBrowser(appId))
            {
                continue;
            }

            var known = before.Find(f => ReferenceEquals(f.Session, session));
            if (known is null)
            {
                known = Follow(session, appId);
                // Windows makes new session objects for every player whenever one comes or goes: take over what the old one knew
                if (before.FindAll(f => f.AppId == appId) is [var previous])
                {
                    known.Live.Report.Offer(previous.Live.Report);
                }
            }

            after.Add(known);
        }

        lock (_gate)
        {
            if (_stop.IsCancellationRequested)
            {
                before = [.. before, .. after];   // closed meanwhile: let go of the new ones too
                after = [];
            }

            _followed = after;
        }

        foreach (var gone in before.Where(f => !after.Contains(f)))
        {
            Unfollow(gone);
        }
    }

    private Followed Follow(GlobalSystemMediaTransportControlsSession session, string appId)
    {
        var live = new LiveState();
        var followed = new Followed(session, appId, live)
        {
            OnPlayback = (sender, _) => FromEvent(() =>
            {
                if (ReadPlaying(sender) is { } playing)
                {
                    live.Report.SetPlaying(playing);
                }
            }, refresh: true),
            OnTimeline = (sender, _) => FromEvent(() =>
            {
                if (ReadPosition(sender) is { } position)
                {
                    live.Report.SetPosition(position);   // shown with the next second's step
                }
            }, refresh: false),
            OnProperties = (_, _) => FromEvent(() => Volatile.Write(ref live.PropertiesStale, 1), refresh: true),
        };
        session.PlaybackInfoChanged += followed.OnPlayback;
        session.TimelinePropertiesChanged += followed.OnTimeline;
        session.MediaPropertiesChanged += followed.OnProperties;
        return followed;
    }

    private void FromEvent(Action store, bool refresh)
    {
        try
        {
            store();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // a session that is closing; the list changes next
        }

        if (refresh)
        {
            SignalRefresh();
        }
    }

    private static void Unfollow(Followed followed)
    {
        try
        {
            followed.Session.PlaybackInfoChanged -= followed.OnPlayback;
            followed.Session.TimelinePropertiesChanged -= followed.OnTimeline;
            followed.Session.MediaPropertiesChanged -= followed.OnProperties;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // on a session that just closed this can throw too
        }
    }

    private void UnfollowAll()
    {
        List<Followed> all;
        lock (_gate)
        {
            all = _followed;
            _followed = [];
        }

        _picked = null;
        all.ForEach(Unfollow);
    }

    /// <summary>
    /// Reads by hand, once, a session no event has come from (a player that was already there when the bar started, or a paused one).
    /// Returns true while a new session still has time to speak for itself.
    /// </summary>
    private bool ReadTheSilent()
    {
        var settling = false;
        foreach (var followed in _followed.Where(f => !f.Live.Report.Known))
        {
            if (DateTimeOffset.UtcNow - followed.Since < Settle)
            {
                settling = true;
                continue;
            }

            followed.Live.Report.Offer(ReadPlaying(followed.Session) ?? false, ReadPosition(followed.Session));
        }

        return settling;
    }

    private static bool? ReadPlaying(GlobalSystemMediaTransportControlsSession session)
        => session.GetPlaybackInfo() is { } info ? info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing : null;

    private static MediaPosition? ReadPosition(GlobalSystemMediaTransportControlsSession session)
        => session.GetTimelineProperties() is { } t ? new MediaPosition(t.StartTime, t.EndTime, t.Position, t.LastUpdatedTime) : null;

    /// <summary>Keep showing this long after pausing — so it can be resumed with the island's ⏯ button.</summary>
    private static readonly TimeSpan PausedLinger = TimeSpan.FromSeconds(30);

    private DateTimeOffset _lastPlaying = DateTimeOffset.MinValue;
    private DateTimeOffset _lastSeen = DateTimeOffset.MinValue;

    /// <summary>
    /// Picks only playback from music programs (browser playback is excluded — user feedback 09-30). Even if Windows' "current" session is a browser,
    /// if Spotify is playing in the background, show that: a playing music app → otherwise the current session (only if it's a music app).
    /// </summary>
    private Followed? PickMusicSession()
    {
        var index = MediaSources.Pick([.. _followed.Select(f => ((string?)f.AppId, f.Live.Report.Playing))], _currentAppId);
        return _picked = index >= 0 ? _followed[index] : null;
    }

    private async Task<ActivityState?> ReadAsync(Followed? followed)
    {
        if (followed is null || !followed.Live.Report.Known)
        {
            return null;
        }

        var playing = followed.Live.Report.Playing;
        if (playing)
        {
            _lastPlaying = DateTimeOffset.UtcNow;
        }
        else if (DateTimeOffset.UtcNow - _lastPlaying > PausedLinger)
        {
            return null;
        }

        if (Volatile.Read(ref followed.Live.PropertiesStale) != 0 || followed.Title.Length == 0 || DateTimeOffset.UtcNow - followed.PropertiesAt >= PropertiesEvery)
        {
            // Cleared before reading: a change meanwhile asks for another read. And in the same step as it is looked at: a change that came
            // between the two was cleared without a new key, and its cover never showed.
            if (Interlocked.Exchange(ref followed.Live.PropertiesStale, 0) != 0)
            {
                // Some players (those built on Chromium) send the new title first, still with the picture of the track before, and the
                // new picture a moment later. Under the same key that one was never loaded: the old cover and its colour stayed under
                // the new song to its end. The look every ten seconds without a change keeps the key.
                followed.ArtVersion = ++_artVersions;
            }

            var props = await followed.Session.TryGetMediaPropertiesAsync();
            followed.PropertiesAt = DateTimeOffset.UtcNow;
            followed.Art = Tuple.Create(props?.Thumbnail, props is null ? null : $"{followed.AppId}|{props.Title}|{props.AlbumTitle}|{followed.ArtVersion}");
            followed.Title = props?.Title?.Trim() ?? string.Empty;
            followed.Artist = props?.Artist?.Trim() ?? string.Empty;
        }

        if (followed.Title.Length == 0)
        {
            return null;
        }

        _art = followed.Art;   // after the check: a moment without track info keeps the track shown, so also its cover and colour

        // Playback position → bar (same progress bar as the timer)
        var bar = followed.Live.Report.Position?.At(DateTimeOffset.UtcNow, playing);
        return new ActivityState
        {
            RawKind = ActivityState.KindMusic,
            Total = bar?.Total,
            Done = bar?.Done,
            // Track title (bold) · artist (dim) — same as the preview. Long text scrolls once to the end and stops, so the artist is included too (user feedback 09-30)
            Name = followed.Title,
            Msg = followed.Artist.Length > 0 ? followed.Artist : null,
            State = "run",
            Stage = playing ? "playing" : "paused",
            SourcePath = "media:" + followed.AppId,   // used by the island to decide "is it the same item"
            UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-10),      // sort behind other items (least urgent)
        };
    }

    /// <summary>Play/pause / previous / next. Failures are silently ignored.</summary>
    public async Task SendAsync(MediaAction action)
    {
        try
        {
            if ((_picked?.Session ?? await FindMusicSessionAsync()) is not { } session)
            {
                return;
            }

            _ = action switch
            {
                MediaAction.PlayPause => await session.TryTogglePlayPauseAsync(),
                MediaAction.Previous => await session.TrySkipPreviousAsync(),
                _ => await session.TrySkipNextAsync(),
            };

            SignalRefresh();   // reflect the new state/track right away instead of waiting for the event or the next look
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
        }
    }

    /// <summary>For a button pressed while the loop is between reconnects: a manager of our own (setting _manager here left it without its events — review 10-03).</summary>
    private static async Task<GlobalSystemMediaTransportControlsSession?> FindMusicSessionAsync()
    {
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        return manager.GetCurrentSession() is { } current && !MediaSources.IsBrowser(current.SourceAppUserModelId)
            ? current
            : manager.GetSessions().FirstOrDefault(s => !MediaSources.IsBrowser(s.SourceAppUserModelId));
    }

    public void Dispose()
    {
        _stop.Cancel();
        try
        {
            if (_manager is not null)
            {
                _manager.CurrentSessionChanged -= _onSession;
                _manager.SessionsChanged -= _onSessions;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // a session that just closed; quitting must go on (it stopped the rest of the clean-up — review 10-03)
        }

        UnfollowAll();
        _stop.Dispose();
        _wake.Dispose();
    }
}

internal enum MediaAction
{
    PlayPause,
    Previous,
    Next,
}
