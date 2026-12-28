using IsleBar.Core.Supervisor;
using Xunit;

namespace IsleBar.Core.Tests;

public class RelaunchBackoffTests
{
    [Fact]
    public void Repeated_crashes_double_up_to_60_seconds()
    {
        var b = new RelaunchBackoff();
        var quick = TimeSpan.FromSeconds(2);
        var waits = Enumerable.Range(0, 9).Select(_ => b.After(ExitCodes.Abnormal, quick).TotalSeconds).ToArray();
        Assert.Equal(new double[] { 1, 2, 4, 8, 16, 32, 60, 60, 60 }, waits);
    }

    [Fact]
    public void A_crash_loop_waits_ten_minutes_until_a_run_goes_well()
    {
        var b = new RelaunchBackoff();
        var quick = TimeSpan.FromSeconds(2);
        var waits = Enumerable.Range(0, 12).Select(_ => b.After(ExitCodes.Abnormal, quick)).ToArray();
        Assert.All(waits[..9], w => Assert.True(w <= RelaunchBackoff.Max));
        Assert.Equal(RelaunchBackoff.CrashLoopWait, waits[9]);
        Assert.Equal(RelaunchBackoff.CrashLoopWait, waits[11]);
        Assert.True(b.InCrashLoop);
        Assert.Equal(TimeSpan.FromSeconds(1), b.After(ExitCodes.Abnormal, TimeSpan.FromMinutes(5)));
        Assert.False(b.InCrashLoop);
    }

    [Fact]
    public void Restart_request_is_immediate()
        => Assert.Equal(TimeSpan.Zero, new RelaunchBackoff().After(ExitCodes.RestartRequested, TimeSpan.FromSeconds(1)));

    [Theory]
    [InlineData(ExitCodes.UserQuit, false)]
    [InlineData(ExitCodes.RestartRequested, true)]
    [InlineData(unchecked((int)0xC000027B), true)]
    [InlineData(null, true)]   // its exit code could not be read: it must not stay gone
    public void A_bar_taken_over_is_relaunched_like_a_started_one(int? code, bool relaunch)
        => Assert.Equal(relaunch, ExitCodes.ShouldRelaunch(ExitCodes.OfAdopted(code)));

    [Theory]
    [InlineData(-3600, true)]   // the bar was there before the supervisor that takes it over
    [InlineData(0, true)]
    [InlineData(1, false)]      // IsleBar started once more, just giving up
    [InlineData(null, true)]    // its start time could not be read: watched, as it always was
    public void Only_a_bar_older_than_the_supervisor_is_taken_over(int? secondsAfter, bool taken)
    {
        var supervisor = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(taken, ExitCodes.CanBeLeftBehind(secondsAfter is { } s ? supervisor.AddSeconds(s) : null, supervisor));
    }

    [Theory]
    [InlineData(ExitCodes.AlreadyRunning, 0)]   // a program that runs the installed exe to see whether it starts must not read a failure
    [InlineData(ExitCodes.UserQuit, 0)]
    [InlineData(ExitCodes.Abnormal, ExitCodes.Abnormal)]
    [InlineData(unchecked((int)0xC000027B), unchecked((int)0xC000027B))]
    public void A_second_start_that_finds_IsleBar_running_ends_well_for_whoever_started_it(int code, int forWindows)
        => Assert.Equal(forWindows, ExitCodes.ForWindows(code));

    [Fact]
    public void Resets_after_running_well_for_a_while()
    {
        var b = new RelaunchBackoff();
        b.After(ExitCodes.Abnormal, TimeSpan.FromSeconds(1));
        b.After(ExitCodes.Abnormal, TimeSpan.FromSeconds(1));
        Assert.Equal(TimeSpan.FromSeconds(1), b.After(ExitCodes.Abnormal, TimeSpan.FromMinutes(5)));
    }
}
