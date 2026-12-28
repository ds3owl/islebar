using IsleBar.Core.Island;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>Questions of a Codex session's agents (reproduced with Codex 0.179 on 2026-12-25).</summary>
public sealed class CodexAsksTests
{
    private const string Session = "019f2134-0000-7000-8000-000000000001";
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static HookAction? Hook(string name, string? agent = null, string command = "a")
        => AgentHook.FromCodexHook($$"""{"hook_event_name":"{{name}}","session_id":"{{Session}}","prompt":"Fix it","tool_name":"Bash","tool_input":{"command":"{{command}}"}{{(agent is null ? "" : $",\"agent_id\":\"{agent}\"")}}}""");

    private static ActivityState? After(ActivityState? current, HookAction? action, CodexAnswer answer = CodexAnswer.Unknown, bool auto = false)
        => CodexAsks.After(action!, current, Now, _ => answer, _ => auto);

    [Fact]
    public void A_subagents_instructions_and_end_change_nothing()
    {
        Assert.Null(Hook("UserPromptSubmit", "sub"));
        Assert.Null(Hook("Stop", "sub"));
    }

    [Fact]
    public void Only_the_agent_that_asked_answers_its_question()
    {
        var asking = After(After(null, Hook("UserPromptSubmit")), Hook("PermissionRequest", "sub"))!;
        Assert.Equal(ActivityKind.AgentPermission, asking.Kind);
        Assert.Null(After(asking, Hook("PostToolUse", command: "b")));
        var working = After(asking, Hook("PostToolUse", "sub"))!;
        Assert.Equal(ActivityKind.AgentWorking, working.Kind);
        Assert.Null(working.Asks);
    }

    [Fact]
    public void A_question_outlives_the_main_turn_and_ends_in_done()
    {
        var asking = After(After(null, Hook("UserPromptSubmit")), Hook("PermissionRequest", "sub"))!;
        var kept = After(asking, Hook("Stop"))!;
        Assert.Equal(ActivityKind.AgentPermission, kept.Kind);
        Assert.Equal(ActivityKind.AgentDone, After(kept, Hook("PostToolUse", "sub"))!.Kind);
        Assert.Equal(ActivityKind.AgentPermission, CodexAsks.Stopped(asking, _ => CodexAnswer.Unknown)!.Kind);
        Assert.Null(CodexAsks.Stopped(asking, _ => CodexAnswer.Answered));
    }

    [Fact]
    public void A_subagent_asking_after_the_main_turn_was_stopped_does_not_leave_working()
    {
        var asking = After(null, Hook("PermissionRequest", "sub"))!;
        Assert.Equal(ActivityKind.AgentPermission, asking.Kind);
        Assert.Equal(ActivityKind.AgentDone, After(asking, Hook("PostToolUse", "sub"))!.Kind);
    }

    [Fact]
    public void Automatic_review_lights_the_orange_only_when_it_takes_too_long()
    {
        var working = After(After(null, Hook("UserPromptSubmit")), Hook("PermissionRequest"), auto: true)!;
        Assert.Equal(ActivityKind.AgentWorking, working.Kind);
        Assert.Null(CodexAsks.Review(working, Now.AddSeconds(30), _ => CodexAnswer.Waiting));
        Assert.Equal(ActivityKind.AgentPermission, CodexAsks.Review(working, Now.AddSeconds(90), _ => CodexAnswer.Waiting)!.Kind);
        Assert.Null(CodexAsks.Review(working, Now.AddSeconds(90), _ => CodexAnswer.InScript));   // allowed, and its command runs on
        Assert.Null(After(working, Hook("PostToolUse"))!.Asks);
    }

    [Fact]
    public void The_record_shows_a_refused_call_a_stopped_turn_and_the_reviewer()
    {
        var path = Path.GetTempFileName();
        try
        {
            string Line(int s, string type, string payload) => $$"""{"timestamp":"{{Now.AddSeconds(s):O}}","type":"{{type}}","payload":{{payload}}}""" + "\n";
            var ask = new CodexAsk { At = Now.ToUnixTimeMilliseconds() / 1000.0, Record = path };
            File.WriteAllText(path, Line(-9, "turn_context", """{"approvals_reviewer":"auto_review"}"""));
            Assert.True(CodexAsks.IsAutoReviewed(path));
            Assert.Equal(CodexAnswer.Unknown, CodexAsks.AnswerTo(ask));
            File.AppendAllText(path, Line(-1, "response_item", """{"type":"function_call","call_id":"c1"}"""));
            Assert.Equal(CodexAnswer.Waiting, CodexAsks.AnswerTo(ask));
            File.AppendAllText(path, Line(5, "event_msg", """{"type":"item_completed","item":{"type":"CommandExecution","status":"declined"}}"""));
            Assert.Equal(CodexAnswer.Answered, CodexAsks.AnswerTo(ask));
            Assert.True(CodexAsks.IsStopped(Line(6, "event_msg", """{"type":"turn_aborted","reason":"interrupted"}""")));
            Assert.False(CodexAsks.IsStopped(Line(6, "event_msg", """{"type":"turn_aborted","reason":"replaced"}""")));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>The records of Codex's newer models: every command comes from a script, whose call has a result long before the question.</summary>
    [Fact]
    public void A_question_from_a_script_that_runs_on_stays_open()
    {
        static string Call(string id, string name, string arguments = "{}") => $$"""{"type":"{{(name == "exec" ? "custom_tool_call" : "function_call")}}","name":"{{name}}","call_id":"{{id}}","arguments":{{System.Text.Json.JsonSerializer.Serialize(arguments)}}}""";
        static string Result(string id, string text) => $$"""{"type":"function_call_output","call_id":"{{id}}","output":[{"type":"input_text","text":"{{text}}\nWall time 1.0 seconds"}]}""";
        static string Refused(string command) => $$$"""{"type":"item_completed","item":{"type":"CommandExecution","status":"declined","command":["powershell.exe","-Command","{{{command}}}"]}}""";
        const string Wait = """{"cell_id":"1","yield_time_ms":10000}""";
        (int, string)[] asked = [(-3, Call("c1", "exec")), (-2, Result("c1", "Script running with cell ID 1"))];

        Assert.Equal(CodexAnswer.InScript, Answer(asked));
        Assert.Equal(CodexAnswer.InScript, Answer([.. asked, (4, Call("c2", "wait", Wait))]));

        // a result that was on its way before the question was put up proves nothing; one after that was held back until the answer
        Assert.Equal(CodexAnswer.InScript, Answer([.. asked, (1, Call("c2", "wait", Wait)), (2, Result("c2", "Script running with cell ID 1"))]));
        Assert.Equal(CodexAnswer.Answered, Answer([.. asked, (4, Call("c2", "wait", Wait)), (30, Result("c2", "Script running with cell ID 1"))]));
        Assert.Equal(CodexAnswer.Answered, Answer([.. asked, (4, Call("c2", "wait", Wait)), (6, Result("c2", "Script completed"))]));

        // Allowed, a command that keeps running: the next script's result shows it, whatever that script did — but not in the first ten
        // seconds, when it may have been on its way. Answered that quickly, the question ends with the agent's next step after them, or
        // with the turn.
        (int, string)[] quick = [.. asked, (5, Call("c2", "exec")), (6, Result("c2", "Script completed"))];
        Assert.Equal(CodexAnswer.InScript, Answer(quick));
        Assert.Equal(CodexAnswer.Answered, Answer([.. quick, (12, Call("c3", "exec")), (13, Result("c3", "Script failed"))]));
        Assert.Equal(CodexAnswer.Answered, Answer([.. quick, (8, """{"type":"task_complete"}""")]));
        Assert.Equal(CodexAnswer.InScript, Answer([.. asked, (12, Call("c2", "exec"))]));

        // Codex turns a call with a mistake in it away at once, also while the question is on the screen (review 12-25)
        (int, string)[] refused = [.. asked, (12, Call("c2", "exec")), (13, Result("c2", "exec pragma must be valid JSON with supported fields")),
            (14, Call("c3", "wait", Wait)), (15, Result("c3", "failed to parse function arguments: invalid type"))];
        Assert.Equal(CodexAnswer.InScript, Answer(refused));
        Assert.Equal(CodexAnswer.InScript, Answer([.. asked, (12, Call("c2", "exec")), (13, """{"type":"custom_tool_call_output","call_id":"c2","output":"exec expects raw JavaScript source text"}""")]));
        Assert.Equal(CodexAnswer.Answered, Answer([.. refused, (16, Call("c4", "wait", Wait)), (30, Result("c4", "Script terminated"))]));

        // refusing one of two questions asked side by side
        Assert.Equal(CodexAnswer.InScript, Answer([.. asked, (4, Refused("b"))]));
        Assert.Equal(CodexAnswer.Answered, Answer([.. asked, (4, Refused("a"))]));

        var two = After(After(After(null, Hook("UserPromptSubmit")), Hook("PermissionRequest")), Hook("PermissionRequest", command: "b"), CodexAnswer.InScript)!;
        Assert.Equal(2, two.Asks!.Count);
        Assert.Equal(ActivityKind.AgentPermission, After(two, Hook("PostToolUse"), CodexAnswer.InScript)!.Kind);
        Assert.Null(CodexAsks.Review(two, Now, _ => CodexAnswer.InScript));
    }

    private static CodexAnswer Answer((int At, string Payload)[] record)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(path, record.Select(l => $$"""{"timestamp":"{{Now.AddSeconds(l.At):O}}","type":"response_item","payload":{{l.Payload}}}"""));
            return CodexAsks.AnswerTo(new CodexAsk { At = Now.ToUnixTimeMilliseconds() / 1000.0, Record = path, Call = CodexAsks.CallOf("Bash", new System.Text.Json.Nodes.JsonObject { ["command"] = "a" }) });
        }
        finally
        {
            File.Delete(path);
        }
    }
}
