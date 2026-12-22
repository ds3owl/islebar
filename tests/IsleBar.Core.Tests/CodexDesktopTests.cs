using IsleBar.Core.Island;
using IsleBar.Core.Launch;
using Xunit;

namespace IsleBar.Core.Tests;

public class CodexDesktopTests
{
    private static readonly Guid A = Guid.Parse("019f2134-babb-7111-abcd-123456789abc");
    private static readonly Guid B = Guid.Parse("019f2134-ffee-7222-bbaa-0123456789ab");
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(12345678);

    private static ActivityState Done(Guid id) => new()
    {
        RawKind = ActivityState.KindAgentDone,
        Agent = AgentKind.Codex,
        Pid = 42,
        UpdatedAt = Now.AddSeconds(-1),
        Transcript = $@"C:\path\rollout-2026-12-14T01-02-03-{id:D}.jsonl",
    };

    [Fact]
    public void Only_the_viewed_thread_clears_even_with_shared_process_and_short_id()
    {
        var route = CodexDesktop.ParseRoute($$$"""{"route":"/local/{{{B:D}}}","row":{"sidebarThreadLocationId":"chats"}}""");
        Assert.Equal(B, route);
        Assert.True(CodexDesktop.Seen(Done(B), Now, route, route));
        Assert.False(CodexDesktop.Seen(Done(A), Now, route, route));
    }

    [Fact]
    public void Changing_or_unknown_route_never_acknowledges()
    {
        Assert.False(CodexDesktop.Seen(Done(A), Now, A, B));
        Assert.False(CodexDesktop.Seen(Done(B), Now, A, B));
        Assert.False(CodexDesktop.Seen(Done(A), Now, null, A));
        Assert.False(CodexDesktop.Seen(Done(A), Now, null, null));
        var state = Done(B);
        state.Transcript = null;
        Assert.False(CodexDesktop.Seen(state, Now, B, B));
    }

    [Fact]
    public void Input_before_or_at_completion_does_not_count()
    {
        var state = Done(A);
        Assert.False(CodexDesktop.Seen(state, state.UpdatedAt.AddMilliseconds(-1), A, A));
        Assert.False(CodexDesktop.Seen(state, state.UpdatedAt, A, A));
    }

    [Theory]
    [InlineData("agent-working", "codex")]
    [InlineData("agent-permission", "codex")]
    [InlineData("agent-done", "claude")]
    [InlineData("timer", "codex")]
    public void Other_states_are_untouched(string kind, string agent)
    {
        var state = Done(A);
        state.RawKind = kind;
        state.Agent = agent;
        Assert.False(CodexDesktop.Seen(state, Now, A, A));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"route":42}""")]
    [InlineData("""{"route":"/local/019f2134"}""")]
    [InlineData("""{"route":"/remote/019f2134-babb-7111-abcd-123456789abc"}""")]
    [InlineData("""{"route":"/local/019f2134-babb-7111-abcd-123456789abc/other"}""")]
    public void Unknown_route_is_not_a_match(string? value)
        => Assert.Null(CodexDesktop.ParseRoute(value));

    [Fact]
    public void Extracts_only_the_full_rollout_id_without_opening_a_file()
    {
        Assert.Equal(A, CodexDesktop.ThreadId($"/missing/rollout-2026-12-14T01-02-03-{A:D}.jsonl"));
        Assert.Null(CodexDesktop.ThreadId($"file-{A:D}.jsonl"));
        Assert.Null(CodexDesktop.ThreadId($"/rollout-{A:D}/other.jsonl"));
        Assert.Null(CodexDesktop.ThreadId("rollout-019f2134.jsonl"));
        Assert.Null(CodexDesktop.ThreadId("x"));
    }
}
