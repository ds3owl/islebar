using IsleBar.Core.Ui;
using Xunit;

namespace IsleBar.Core.Tests;

public class ReadRetryPolicyTests
{
    private static readonly TimeSpan[] Delays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15)];
    private static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(2);

    private static ReadRetryPolicy NewPolicy() => new(Delays, Cooldown);

    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);

    /// <summary>A policy whose first burst failed every try, with its generation and when it gave up.</summary>
    private static ReadRetryPolicy GivenUp(out int generation, out TimeSpan gaveUpAt)
    {
        var policy = NewPolicy();
        generation = policy.Begin();
        var now = TimeSpan.Zero;
        ReadRetryStep step;
        while ((step = policy.Complete(generation, success: false, now)).Outcome == ReadRetryOutcome.Retry)
        {
            now += step.Delay;
            Assert.True(policy.TryResume(generation));
        }

        Assert.Equal(ReadRetryOutcome.GaveUp, step.Outcome);
        gaveUpAt = now;
        return policy;
    }

    [Fact]
    public void FailedStartupRead_RetriesWithGrowingDelaysThenGivesUp()
    {
        var policy = NewPolicy();
        var generation = policy.Begin();
        var now = TimeSpan.Zero;
        for (var i = 0; i < Delays.Length; i++)
        {
            var step = policy.Complete(generation, success: false, now);
            Assert.Equal(new ReadRetryStep(ReadRetryOutcome.Retry, Delays[i], i + 1), step);
            now += step.Delay;
            Assert.True(policy.TryResume(generation));
        }

        Assert.Equal(new ReadRetryStep(ReadRetryOutcome.GaveUp, TimeSpan.Zero, Delays.Length + 1), policy.Complete(generation, success: false, now));
        Assert.False(policy.IsBusy);
        Assert.False(policy.TryResume(generation));
    }

    [Fact]
    public void RetryAfterStartupFailure_Recovers()
    {
        var policy = NewPolicy();
        var generation = policy.Begin();
        Assert.Equal(ReadRetryOutcome.Retry, policy.Complete(generation, success: false, At(0)).Outcome);
        Assert.True(policy.TryResume(generation));
        Assert.Equal(ReadRetryOutcome.Succeeded, policy.Complete(generation, success: true, At(2)).Outcome);
        Assert.False(policy.IsBusy);
        Assert.False(policy.TryResume(generation));
    }

    [Fact]
    public void RepeatedTriggers_WhileReadingOrWaiting_StartNoSecondRead()
    {
        var policy = NewPolicy();
        var generation = policy.Begin();
        Assert.False(policy.TryTrigger(At(0)));   // the startup read is still running
        Assert.Equal(ReadRetryOutcome.Retry, policy.Complete(generation, success: false, At(0)).Outcome);
        for (var tick = 1; tick < 8; tick++)   // polled every 250 ms while the 2 s retry waits
        {
            Assert.False(policy.TryTrigger(At(tick * 0.25)));
        }

        Assert.True(policy.TryResume(generation));
        Assert.False(policy.TryTrigger(At(2)));
    }

    [Fact]
    public void SameGeneration_CompletesAndResumesOnlyOnce()
    {
        var policy = NewPolicy();
        var generation = policy.Begin();
        Assert.False(policy.TryResume(generation));   // reading, not waiting
        Assert.Equal(ReadRetryOutcome.Retry, policy.Complete(generation, success: false, At(0)).Outcome);
        Assert.Equal(ReadRetryOutcome.Stale, policy.Complete(generation, success: true, At(0)).Outcome);   // a duplicate read's result
        Assert.True(policy.TryResume(generation));
        Assert.False(policy.TryResume(generation));
        Assert.Equal(ReadRetryOutcome.Succeeded, policy.Complete(generation, success: true, At(2)).Outcome);
        Assert.Equal(ReadRetryOutcome.Stale, policy.Complete(generation, success: true, At(2)).Outcome);
    }

    [Fact]
    public void StaleSuccess_FromAnOlderTheme_IsIgnored()
    {
        var policy = NewPolicy();
        var old = policy.Begin();
        var current = policy.Begin();   // theme change while the first read runs
        Assert.Equal(ReadRetryOutcome.Stale, policy.Complete(old, success: true, At(1)).Outcome);
        Assert.True(policy.IsBusy);   // still waiting for the current theme's read
        Assert.False(policy.TryTrigger(At(1)));
        Assert.Equal(ReadRetryOutcome.Succeeded, policy.Complete(current, success: true, At(2)).Outcome);
    }

    [Fact]
    public void StaleFailures_SpendNoRetries()
    {
        var policy = NewPolicy();
        var old = policy.Begin();
        var current = policy.Begin();
        for (var i = 0; i <= Delays.Length; i++)
        {
            Assert.Equal(ReadRetryOutcome.Stale, policy.Complete(old, success: false, At(i)).Outcome);
        }

        Assert.Equal(new ReadRetryStep(ReadRetryOutcome.Retry, Delays[0], 1), policy.Complete(current, success: false, At(10)));
    }

    [Fact]
    public void NewThemeWhileARetryWaits_EndsTheOldLoop()
    {
        var policy = NewPolicy();
        var old = policy.Begin();
        Assert.Equal(ReadRetryOutcome.Retry, policy.Complete(old, success: false, At(0)).Outcome);
        var current = policy.Begin();
        Assert.False(policy.TryResume(old));
        Assert.Equal(ReadRetryOutcome.Succeeded, policy.Complete(current, success: true, At(1)).Outcome);
    }

    [Fact]
    public void SwitchAfterGivingUp_WaitsForCooldownThenGetsAFullBurst()
    {
        var policy = GivenUp(out var generation, out var gaveUpAt);
        Assert.False(policy.TryTrigger(gaveUpAt + Cooldown - TimeSpan.FromMilliseconds(1)));
        Assert.True(policy.TryTrigger(gaveUpAt + Cooldown));
        Assert.Equal(generation, policy.Generation);
        Assert.Equal(new ReadRetryStep(ReadRetryOutcome.Retry, Delays[0], 1), policy.Complete(generation, success: false, gaveUpAt + Cooldown));
        Assert.True(policy.TryResume(generation));
        Assert.Equal(ReadRetryOutcome.Succeeded, policy.Complete(generation, success: true, gaveUpAt + Cooldown + Delays[0]).Outcome);
    }

    [Fact]
    public void NewThemeDuringCooldown_StartsANewLoadAtOnce()
    {
        var policy = GivenUp(out var old, out var gaveUpAt);
        var current = policy.Begin();
        Assert.NotEqual(old, current);
        Assert.True(policy.IsBusy);
        Assert.Equal(ReadRetryOutcome.Succeeded, policy.Complete(current, success: true, gaveUpAt).Outcome);
    }

    [Fact]
    public void Reset_DropsTheReadInFlightAndTheCooldown()
    {
        var policy = GivenUp(out _, out var gaveUpAt);
        Assert.True(policy.TryTrigger(gaveUpAt + Cooldown));
        var reading = policy.Generation;
        policy.Reset();
        Assert.False(policy.IsBusy);
        Assert.Equal(ReadRetryOutcome.Stale, policy.Complete(reading, success: true, gaveUpAt + Cooldown).Outcome);
        Assert.True(policy.TryTrigger(gaveUpAt + Cooldown));
    }

    [Fact]
    public void TriggerAfterSuccess_ReadsAgainOnce()   // e.g. a new pixel size still missing
    {
        var policy = NewPolicy();
        var generation = policy.Begin();
        Assert.Equal(ReadRetryOutcome.Succeeded, policy.Complete(generation, success: true, At(0)).Outcome);
        Assert.True(policy.TryTrigger(At(1)));
        Assert.False(policy.TryTrigger(At(1)));
    }

    [Fact]
    public void NoLogoInstalled_AnHourOfPolling_ReadsOnlyInBoundedBursts()
    {
        var policy = NewPolicy();
        var generation = policy.Begin();
        var reads = 0;
        TimeSpan? resumeAt = null;

        void Read(TimeSpan now)
        {
            reads++;
            var step = policy.Complete(generation, success: false, now);
            resumeAt = step.Outcome == ReadRetryOutcome.Retry ? now + step.Delay : null;
        }

        Read(TimeSpan.Zero);
        var hour = TimeSpan.FromHours(1);
        for (var now = TimeSpan.Zero; now < hour; now += TimeSpan.FromMilliseconds(250))
        {
            if (resumeAt <= now && policy.TryResume(generation))
            {
                Read(now);
            }

            if (policy.TryTrigger(now))   // a Codex alert polled 4 times a second
            {
                Read(now);
            }
        }

        var burst = Delays.Length + 1;
        var cycle = Delays.Aggregate(TimeSpan.Zero, (sum, delay) => sum + delay) + Cooldown;
        Assert.True(reads > burst);   // the cooldown does let a later trigger try again
        Assert.True(reads <= ((int)(hour / cycle) + 1) * burst, $"{reads} reads");
    }

    [Fact]
    public void NoDelays_GivesUpOnTheFirstFailure()
    {
        var policy = new ReadRetryPolicy([], Cooldown);
        var generation = policy.Begin();
        Assert.Equal(new ReadRetryStep(ReadRetryOutcome.GaveUp, TimeSpan.Zero, 1), policy.Complete(generation, success: false, At(0)));
    }

    [Fact]
    public void NegativeDelayOrCooldown_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReadRetryPolicy([TimeSpan.FromSeconds(-1)], Cooldown));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReadRetryPolicy(Delays, TimeSpan.FromSeconds(-1)));
    }
}
