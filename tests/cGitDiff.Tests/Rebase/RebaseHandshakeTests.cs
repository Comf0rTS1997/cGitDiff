using cGitDiff.Core.Rebase;

namespace cGitDiff.Tests.Rebase;

public sealed class RebaseHandshakeTests
{
    private const string Todo = "pick aaa1111 first\npick bbb2222 second\n";

    [Fact]
    public async Task The_client_and_the_server_exchange_a_todo_over_the_pipe()
    {
        var responder = new RebaseScriptedResponder(lines => [.. lines.Reverse()], message => message);
        await using var session = new RebaseEditorSession(new RebaseTodoService(), responder, RebaseEditorOptions.ForExecutable("cGitDiff.exe"), RebaseCommentSyntax.Default, RebaseTestSessions.NoDirectory);
        session.Start();

        RebaseEditorResponse response = await RebaseEditorClient.ExchangeAsync(PipeOf(session), new RebaseEditorRequest(RebaseEditorProtocol.TodoKind, "todo", Todo), CancellationToken.None);

        Assert.True(response.Accepted);
        Assert.Equal("pick bbb2222 # second\npick aaa1111 # first\n", response.Content);
    }

    [Fact]
    public async Task One_server_answers_several_editor_runs_one_after_another_with_unicode_intact()
    {
        var responder = new RebaseScriptedResponder(lines => lines, message => message + "ü – 日本語\n");
        await using var session = new RebaseEditorSession(new RebaseTodoService(), responder, RebaseEditorOptions.ForExecutable("cGitDiff.exe"), RebaseCommentSyntax.Default, RebaseTestSessions.NoDirectory);
        session.Start();
        string pipe = PipeOf(session);

        RebaseEditorResponse first = await RebaseEditorClient.ExchangeAsync(pipe, new RebaseEditorRequest(RebaseEditorProtocol.MessageKind, "m", "one\n"), CancellationToken.None);
        RebaseEditorResponse second = await RebaseEditorClient.ExchangeAsync(pipe, new RebaseEditorRequest(RebaseEditorProtocol.MessageKind, "m", "two\n"), CancellationToken.None);

        Assert.Equal("one\nü – 日本語\n", first.Content);
        Assert.Equal("two\nü – 日本語\n", second.Content);
    }

    [Fact]
    public async Task A_cancel_reaches_the_client_as_a_refusal()
    {
        await using var session = new RebaseEditorSession(new RebaseTodoService(), new RebaseScriptedResponder(_ => null, message => message), RebaseEditorOptions.ForExecutable("cGitDiff.exe"), RebaseCommentSyntax.Default, RebaseTestSessions.NoDirectory);
        session.Start();

        RebaseEditorResponse response = await RebaseEditorClient.ExchangeAsync(PipeOf(session), new RebaseEditorRequest(RebaseEditorProtocol.TodoKind, "todo", Todo), CancellationToken.None);

        Assert.False(response.Accepted);
    }

    [Fact]
    public async Task A_failing_responder_is_kept_as_the_failure_and_answered_as_a_refusal()
    {
        var responder = new RebaseScriptedResponder(_ => throw new InvalidOperationException("dialog broke"), message => message);
        await using var session = new RebaseEditorSession(new RebaseTodoService(), responder, RebaseEditorOptions.ForExecutable("cGitDiff.exe"), RebaseCommentSyntax.Default, RebaseTestSessions.NoDirectory);
        session.Start();

        RebaseEditorResponse response = await RebaseEditorClient.ExchangeAsync(PipeOf(session), new RebaseEditorRequest(RebaseEditorProtocol.TodoKind, "todo", Todo), CancellationToken.None);

        Assert.False(response.Accepted);
        Assert.Equal("dialog broke", session.Failure?.Message);
    }

    [Fact]
    public async Task A_client_with_no_app_listening_times_out_so_it_can_fall_back_to_a_dialog_of_its_own()
    {
        using var shortWait = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => RebaseEditorClient.ExchangeAsync(RebaseEditorProtocol.PipePrefix + Guid.NewGuid().ToString("N"), new RebaseEditorRequest(RebaseEditorProtocol.TodoKind, "todo", Todo), shortWait.Token));
    }

    private static string PipeOf(RebaseEditorSession session)
    {
        return session.Environment[RebaseEditorProtocol.PipeVariable]!;
    }
}
