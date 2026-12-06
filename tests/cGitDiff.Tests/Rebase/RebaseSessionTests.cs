using cGitDiff.Core.Rebase;

namespace cGitDiff.Tests.Rebase;

public sealed class RebaseSessionTests : IDisposable
{
    private const string Todo = "pick aaa1111 # first\npick bbb2222 # second\npick ccc3333 # third\n";

    private readonly RebaseTodoService todos = new();
    private readonly RebaseTestSessions folder = new();

    public void Dispose()
    {
        folder.Dispose();
    }

    [Fact]
    public async Task The_todo_request_is_answered_with_the_serialized_edit()
    {
        var responder = new RebaseScriptedResponder(lines => [.. lines.Reverse()], message => message);
        await using RebaseEditorSession session = NewSession(responder);

        RebaseEditorResponse response = await session.HandleAsync(Request(RebaseEditorProtocol.TodoKind, Todo), CancellationToken.None);

        Assert.True(response.Accepted);
        Assert.Equal("pick ccc3333 # third\npick bbb2222 # second\npick aaa1111 # first\n", response.Content);
        Assert.False(session.WasCancelled);
    }

    [Fact]
    public async Task Closing_the_todo_list_answers_a_cancel_and_marks_the_session_cancelled()
    {
        await using RebaseEditorSession session = NewSession(new RebaseScriptedResponder(_ => null, message => message));

        RebaseEditorResponse response = await session.HandleAsync(Request(RebaseEditorProtocol.TodoKind, Todo), CancellationToken.None);

        Assert.False(response.Accepted);
        Assert.True(session.WasCancelled);
    }

    [Fact]
    public async Task A_reword_message_is_answered_from_the_store_for_the_commit_git_is_applying()
    {
        var responder = new RebaseScriptedResponder(lines => Reword(lines, "bbb2222", "second, but better\n\nWith a body."), _ => "never used");
        await using RebaseEditorSession session = NewSession(responder);
        await session.HandleAsync(Request(RebaseEditorProtocol.TodoKind, Todo), CancellationToken.None);
        folder.WriteDone("pick aaa1111 # first", "reword bbb2222 # second");

        RebaseEditorResponse response = await session.HandleAsync(Request(RebaseEditorProtocol.MessageKind, "second\n\n# Please enter the commit message\n"), CancellationToken.None);

        Assert.Equal("second, but better\n\nWith a body.\n", response.Content);
        Assert.Empty(responder.MessagesSeen);
        Assert.True(File.Exists(folder.StorePath));
    }

    [Fact]
    public async Task A_new_session_over_the_same_folder_still_answers_the_reword_typed_before_the_stop()
    {
        var first = new RebaseScriptedResponder(lines => Reword(lines, "bbb2222", "typed before the stop"), _ => "never used");
        await using (RebaseEditorSession before = NewSession(first))
        {
            await before.HandleAsync(Request(RebaseEditorProtocol.TodoKind, Todo), CancellationToken.None);
        }

        folder.WriteDone("pick aaa1111 # first", "edit bbb2222 # second", "reword ccc3333 # third");
        var second = new RebaseScriptedResponder(lines => lines, _ => "never used");
        await using RebaseEditorSession after = NewSession(second);
        folder.WriteDone("pick aaa1111 # first", "pick bbb2222 # second", "reword bbb2222 # second");

        RebaseEditorResponse response = await after.HandleAsync(Request(RebaseEditorProtocol.MessageKind, "second\n"), CancellationToken.None);

        Assert.Equal("typed before the stop\n", response.Content);
        Assert.Empty(second.MessagesSeen);
    }

    [Fact]
    public async Task A_squash_message_is_never_taken_for_the_reword_of_a_commit_with_the_same_subject()
    {
        var responder = new RebaseScriptedResponder(lines => Reword(lines, "ccc3333", "C new message"), message => "joined: " + message.Trim());
        await using RebaseEditorSession session = NewSession(responder);
        await session.HandleAsync(Request(RebaseEditorProtocol.TodoKind, "pick aaa1111 # WIP\nsquash bbb2222 # fix\nreword ccc3333 # WIP\n"), CancellationToken.None);
        folder.WriteDone("pick aaa1111 # WIP", "squash bbb2222 # fix");

        RebaseEditorResponse squash = await session.HandleAsync(Request(RebaseEditorProtocol.MessageKind, "WIP\n\nfix\n"), CancellationToken.None);
        folder.WriteDone("pick aaa1111 # WIP", "squash bbb2222 # fix", "reword ccc3333 # WIP");
        RebaseEditorResponse reword = await session.HandleAsync(Request(RebaseEditorProtocol.MessageKind, "WIP\n"), CancellationToken.None);

        Assert.Equal("joined: WIP\n\nfix\n", squash.Content);
        Assert.Equal("C new message\n", reword.Content);
    }

    [Fact]
    public async Task A_message_the_session_cannot_place_goes_to_the_responder_without_the_comment_lines()
    {
        var responder = new RebaseScriptedResponder(lines => lines, message => "joined: " + message.Trim());
        await using RebaseEditorSession session = NewSession(responder);
        await session.HandleAsync(Request(RebaseEditorProtocol.TodoKind, Todo), CancellationToken.None);

        RebaseEditorResponse response = await session.HandleAsync(Request(RebaseEditorProtocol.MessageKind, "# This is a combination of 2 commits.\nfirst\n\nsecond\n# done\n"), CancellationToken.None);

        Assert.Equal("first\n\nsecond\n", Assert.Single(responder.MessagesSeen));
        Assert.Equal("joined: first\n\nsecond\n", response.Content);
    }

    [Fact]
    public async Task A_reword_without_a_stored_message_asks_the_user()
    {
        var responder = new RebaseScriptedResponder(lines => lines, _ => "asked");
        await using RebaseEditorSession session = NewSession(responder);
        await session.HandleAsync(Request(RebaseEditorProtocol.TodoKind, Todo), CancellationToken.None);
        folder.WriteDone("reword bbb2222 # second");

        RebaseEditorResponse response = await session.HandleAsync(Request(RebaseEditorProtocol.MessageKind, "second\n"), CancellationToken.None);

        Assert.Equal("asked\n", response.Content);
        Assert.Single(responder.MessagesSeen);
    }

    [Fact]
    public async Task With_commit_verbose_the_diff_after_the_scissors_line_is_not_part_of_the_message()
    {
        var responder = new RebaseScriptedResponder(lines => lines, message => message);
        await using RebaseEditorSession session = NewSession(responder);
        const string content = "first\n\nsecond\n\n# Please enter the commit message.\n#\n# ------------------------ >8 ------------------------\n# Do not modify or remove the line above.\ndiff --git a/a.txt b/a.txt\n+added\n";

        RebaseEditorResponse response = await session.HandleAsync(Request(RebaseEditorProtocol.MessageKind, content), CancellationToken.None);

        Assert.Equal("first\n\nsecond\n", Assert.Single(responder.MessagesSeen));
        Assert.DoesNotContain("diff --git", response.Content);
    }

    [Fact]
    public async Task A_semicolon_comment_character_keeps_the_hash_lines_of_the_message_and_hides_the_help_rows()
    {
        var responder = new RebaseScriptedResponder(lines => lines, message => message);
        await using RebaseEditorSession session = NewSession(responder, new RebaseCommentSyntax(";"));

        await session.HandleAsync(Request(RebaseEditorProtocol.TodoKind, "pick aaa1111 ; first\n; Rebase 111..222 onto 111 (1 command)\n;\n; Commands:\n"), CancellationToken.None);
        RebaseEditorResponse response = await session.HandleAsync(Request(RebaseEditorProtocol.MessageKind, "Title\n\n# Heading\nbody\n; Please enter the commit message\n"), CancellationToken.None);

        Assert.Single(responder.TodosSeen[0]);
        Assert.Equal("Title\n\n# Heading\nbody\n", response.Content);
    }

    [Fact]
    public void An_auto_comment_character_is_read_off_the_help_text_git_wrote()
    {
        var syntax = new RebaseCommentSyntax("auto");

        Assert.Equal("@", syntax.PrefixFor("Title\n\n# Heading\n\n@ Please enter the commit message for your changes.\n"));
        Assert.Equal(";", syntax.PrefixFor("pick a b\n; Rebase 1..2 onto 1 (1 command)\n"));
        Assert.Equal("#", syntax.PrefixFor("no help text at all\n"));
        Assert.Equal("//", new RebaseCommentSyntax("//").PrefixFor("x"));
        Assert.Equal("#", RebaseCommentSyntax.Default.PrefixFor("x"));
    }

    [Fact]
    public async Task Cancelling_a_message_marks_the_session_cancelled()
    {
        await using RebaseEditorSession session = NewSession(new RebaseScriptedResponder(lines => lines, _ => null));

        RebaseEditorResponse response = await session.HandleAsync(Request(RebaseEditorProtocol.MessageKind, "text\n"), CancellationToken.None);

        Assert.False(response.Accepted);
        Assert.True(session.WasCancelled);
    }

    [Fact]
    public async Task A_todo_git_would_refuse_fails_loudly_instead_of_reaching_git()
    {
        var responder = new RebaseScriptedResponder(lines => [((RebaseTodoCommit)lines[0]) with { Action = RebaseTodoAction.Squash }, .. lines.Skip(1)], message => message);
        await using RebaseEditorSession session = NewSession(responder);

        await Assert.ThrowsAsync<InvalidDataException>(() => session.HandleAsync(Request(RebaseEditorProtocol.TodoKind, Todo), CancellationToken.None));
    }

    [Fact]
    public async Task An_unknown_request_kind_is_refused()
    {
        await using RebaseEditorSession session = NewSession(RebaseScriptedResponder.KeepEverything());

        await Assert.ThrowsAsync<InvalidDataException>(() => session.HandleAsync(Request("other", "x"), CancellationToken.None));
    }

    [Fact]
    public async Task The_environment_points_git_at_both_editors_and_at_this_session()
    {
        RebaseEditorOptions options = RebaseEditorOptions.ForExecutable(@"C:\Program Files\cGitDiff\cGitDiff.exe");
        await using var session = new RebaseEditorSession(todos, RebaseScriptedResponder.KeepEverything(), options, RebaseCommentSyntax.Default, RebaseTestSessions.NoDirectory);

        var environment = session.Environment;

        Assert.Equal("\"C:/Program Files/cGitDiff/cGitDiff.exe\" --sequence-editor", environment["GIT_SEQUENCE_EDITOR"]);
        Assert.Equal("\"C:/Program Files/cGitDiff/cGitDiff.exe\" --editor", environment["GIT_EDITOR"]);
        Assert.StartsWith(RebaseEditorProtocol.PipePrefix, environment[RebaseEditorProtocol.PipeVariable]);
    }

    private static RebaseEditorRequest Request(string kind, string content)
    {
        return new RebaseEditorRequest(kind, "file", content);
    }

    private static IReadOnlyList<RebaseTodoLine> Reword(IReadOnlyList<RebaseTodoLine> lines, string commitId, string message)
    {
        return lines.Select(line => line is RebaseTodoCommit commit && commit.CommitId == commitId ? commit with { Action = RebaseTodoAction.Reword, NewMessage = message } : line).ToList();
    }

    private RebaseEditorSession NewSession(IRebaseEditorResponder responder)
    {
        return NewSession(responder, RebaseCommentSyntax.Default);
    }

    private RebaseEditorSession NewSession(IRebaseEditorResponder responder, RebaseCommentSyntax comments)
    {
        return new RebaseEditorSession(todos, responder, RebaseEditorOptions.ForExecutable("cGitDiff.exe"), comments, folder.Directory);
    }
}
