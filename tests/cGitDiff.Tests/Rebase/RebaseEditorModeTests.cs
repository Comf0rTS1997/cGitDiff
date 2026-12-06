using cGitDiff.Core.Rebase;
using cGitDiff.Rebase;

namespace cGitDiff.Tests.Rebase;

public sealed class RebaseEditorModeTests : IDisposable
{
    private const string Todo = "pick aaa1111 # first\npick bbb2222 # second\n";

    private readonly string directory = TempDirectory.Create("editor-mode");
    private readonly List<(string Title, string Content)> fallbackCalls = [];

    public void Dispose()
    {
        TempDirectory.Delete(directory);
    }

    [Fact]
    public async Task The_sequence_editor_hands_the_todo_to_the_waiting_app_and_writes_back_its_answer()
    {
        string file = WriteFile(Todo);
        var responder = new RebaseScriptedResponder(lines => [.. lines.Reverse()], message => message);
        await using var session = new RebaseEditorSession(new RebaseTodoService(), responder, RebaseEditorOptions.ForExecutable("cGitDiff.exe"), RebaseCommentSyntax.Default, RebaseTestSessions.NoDirectory);
        session.Start();
        var mode = new RebaseSequenceEditorMode(() => PipeOf(session), Fallback(null));

        int exitCode = await Task.Run(() => mode.Run([file]));

        Assert.Equal(0, exitCode);
        Assert.Equal("pick bbb2222 # second\npick aaa1111 # first\n", File.ReadAllText(file));
        Assert.Empty(fallbackCalls);
    }

    [Fact]
    public async Task The_message_editor_writes_the_answer_of_the_app_over_the_message_file()
    {
        string file = WriteFile("# This is a combination of 2 commits.\nfirst\n\nsecond\n");
        var responder = new RebaseScriptedResponder(lines => lines, _ => "joined message\n");
        await using var session = new RebaseEditorSession(new RebaseTodoService(), responder, RebaseEditorOptions.ForExecutable("cGitDiff.exe"), RebaseCommentSyntax.Default, RebaseTestSessions.NoDirectory);
        session.Start();
        var mode = new RebaseMessageEditorMode(() => PipeOf(session), Fallback(null));

        int exitCode = await Task.Run(() => mode.Run([file]));

        Assert.Equal(0, exitCode);
        Assert.Equal("joined message\n", File.ReadAllText(file));
    }

    [Fact]
    public async Task A_cancel_in_the_app_leaves_the_file_alone_and_fails_the_editor_so_git_stops()
    {
        string file = WriteFile(Todo);
        await using var session = new RebaseEditorSession(new RebaseTodoService(), new RebaseScriptedResponder(_ => null, message => message), RebaseEditorOptions.ForExecutable("cGitDiff.exe"), RebaseCommentSyntax.Default, RebaseTestSessions.NoDirectory);
        session.Start();
        var mode = new RebaseSequenceEditorMode(() => PipeOf(session), Fallback(null));

        int exitCode = await Task.Run(() => mode.Run([file]));

        Assert.Equal(RebaseEditorMode.CancelledExitCode, exitCode);
        Assert.Equal(Todo, File.ReadAllText(file));
    }

    [Fact]
    public void With_no_pipe_in_the_environment_the_mode_asks_in_a_dialog_of_its_own()
    {
        string file = WriteFile(Todo);
        var mode = new RebaseSequenceEditorMode(() => null, Fallback("pick bbb2222 # second\n"));

        int exitCode = mode.Run([file]);

        Assert.Equal(0, exitCode);
        Assert.Equal("pick bbb2222 # second\n", File.ReadAllText(file));
        var call = Assert.Single(fallbackCalls);
        Assert.Equal("Rebase todo list", call.Title);
        Assert.Equal(Todo, call.Content);
    }

    [Fact]
    public void Cancelling_the_dialog_of_its_own_fails_the_editor_and_keeps_the_file()
    {
        string file = WriteFile("message\n");
        var mode = new RebaseMessageEditorMode(() => string.Empty, Fallback(null));

        int exitCode = mode.Run([file]);

        Assert.Equal(RebaseEditorMode.CancelledExitCode, exitCode);
        Assert.Equal("message\n", File.ReadAllText(file));
        Assert.Equal("Commit message", Assert.Single(fallbackCalls).Title);
    }

    [Fact]
    public void A_pipe_nobody_listens_on_falls_back_to_the_dialog_after_the_connect_timeout()
    {
        string file = WriteFile(Todo);
        var mode = new RebaseSequenceEditorMode(() => RebaseEditorProtocol.PipePrefix + Guid.NewGuid().ToString("N"), Fallback("edited\n"));

        int exitCode = mode.Run([file]);

        Assert.Equal(0, exitCode);
        Assert.Equal("edited\n", File.ReadAllText(file));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Git_passing_no_file_or_a_missing_file_is_a_failure_not_a_crash(bool passMissingFile)
    {
        var mode = new RebaseSequenceEditorMode(() => null, Fallback(null));

        int exitCode = mode.Run(passMissingFile ? [Path.Combine(directory, "missing")] : []);

        Assert.Equal(RebaseEditorMode.FailedExitCode, exitCode);
        Assert.Empty(fallbackCalls);
    }

    [Fact]
    public void The_modes_answer_to_the_switches_git_is_given()
    {
        Assert.Equal("--sequence-editor", new RebaseSequenceEditorMode().Switch);
        Assert.Equal("--editor", new RebaseMessageEditorMode().Switch);
    }

    private static string PipeOf(RebaseEditorSession session)
    {
        return session.Environment[RebaseEditorProtocol.PipeVariable]!;
    }

    private string WriteFile(string content)
    {
        string path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(path, content);
        return path;
    }

    private Func<string, string, string?> Fallback(string? answer)
    {
        return (title, content) =>
        {
            fallbackCalls.Add((title, content));
            return answer;
        };
    }
}
