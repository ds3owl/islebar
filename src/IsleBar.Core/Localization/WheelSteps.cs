namespace IsleBar.Core.Localization;

/// <summary>
/// Turns mouse-wheel deltas into mode steps (issue #4). One notch (120) = one step. Touchpads and smooth wheels send small
/// deltas, so they add up until a notch is reached. A pause or a change of direction starts again from zero, and one event
/// never moves more than one step, so a free-spinning wheel can't fly through the modes.
/// </summary>
public sealed class WheelSteps
{
    /// <summary>One wheel notch (WHEEL_DELTA).</summary>
    public const int Notch = 120;

    /// <summary>After this long without wheel input, a half-turned notch is forgotten.</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(400);

    /// <summary>Shortest time between two steps.</summary>
    public static readonly TimeSpan MinGap = TimeSpan.FromMilliseconds(120);

    private int _sum;
    private DateTimeOffset _last = DateTimeOffset.MinValue;
    private DateTimeOffset _lastStep = DateTimeOffset.MinValue;

    /// <summary>
    /// Adds one wheel event. Returns the step to take: +1 = next mode (wheel turned toward you, negative delta), -1 = previous,
    /// 0 = nothing yet.
    /// </summary>
    public int Add(int delta, DateTimeOffset now)
    {
        if (delta == 0)
        {
            return 0;
        }

        if (now - _last > Pause || Math.Sign(delta) != Math.Sign(_sum))
        {
            _sum = 0;
        }

        _last = now;
        _sum += delta;
        if (Math.Abs(_sum) < Notch)
        {
            return 0;
        }

        var step = _sum < 0 ? 1 : -1;
        _sum = 0;
        if (now - _lastStep < MinGap)
        {
            return 0;
        }

        _lastStep = now;
        return step;
    }
}
