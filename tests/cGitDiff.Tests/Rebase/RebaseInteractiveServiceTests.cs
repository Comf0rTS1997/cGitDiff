using cGitDiff.Core.Merge;
using cGitDiff.Core.Rebase;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Rebase;

public sealed class RebaseInteractiveServiceTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly RebaseTestEditor editor = new();
    private readonly RebaseInteractiveService service;

    public RebaseInteractiveServiceTests()
    {
        service = new RebaseInteractiveService(ops.Context.Clients, ops.Runner, new RebaseTodoService(), editor.Options);
    }

    public void Dispose()
    {
        editor.Dispose();
        repo.Dispose();
    }

    [Fact]
    public async Task Reordering_two_commits_through_the_editor_handshake_rewrites_the_branch_in_that_order()
    {
        RebaseBase target = FourCommits();
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(lines => [lines[1], lines[0], lines[2]], message => message);

        InteractiveRebaseResult result = await service.StartAsync(context, target, responder, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, result.Outcome);
        Assert.False(result.WasCancelled);
        Assert.Equal("four\ntwo\nthree\none", Subjects());
        Assert.Equal(3, responder.TodosSeen[0].Count);
    }

    [Fact]
    public async Task Squash_and_fixup_join_the_commits_and_ask_for_the_combined_message_once()
    {
        RebaseBase target = FourCommits();
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(lines => Actions(lines, RebaseTodoAction.Pick, RebaseTodoAction.Squash, RebaseTodoAction.Fixup), _ => "two and three\n");

        InteractiveRebaseResult result = await service.StartAsync(context, target, responder, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, result.Outcome);
        Assert.Equal("two and three\none", Subjects());
        Assert.Single(responder.MessagesSeen);
        Assert.Contains("two", responder.MessagesSeen[0]);
        Assert.Contains("three", responder.MessagesSeen[0]);
        Assert.Equal("d\n", File.ReadAllText(System.IO.Path.Combine(repo.Path, "d.txt")));
    }

    [Fact]
    public async Task A_reworded_message_from_the_row_becomes_the_commit_message_without_a_second_question()
    {
        RebaseBase target = FourCommits();
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(
            lines => lines.Select(line => line is RebaseTodoCommit { Subject: "three" } commit ? commit with { Action = RebaseTodoAction.Reword, NewMessage = "third, reworded\n\nWith details." } : line).ToList(),
            message => message);

        InteractiveRebaseResult result = await service.StartAsync(context, target, responder, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, result.Outcome);
        Assert.Equal("four\nthird, reworded\ntwo\none", Subjects());
        Assert.Equal("third, reworded\n\nWith details.", repo.Git("log", "-1", "--format=%B", "HEAD~1").Trim());
        Assert.Empty(responder.MessagesSeen);
    }

    [Fact]
    public async Task Dropping_a_commit_removes_it_from_the_branch()
    {
        RebaseBase target = FourCommits();
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(lines => Actions(lines, RebaseTodoAction.Pick, RebaseTodoAction.Drop, RebaseTodoAction.Pick), message => message);

        await service.StartAsync(context, target, responder, CancellationToken.None);

        Assert.Equal("four\ntwo\none", Subjects());
        Assert.False(File.Exists(System.IO.Path.Combine(repo.Path, "c.txt")));
    }

    [Fact]
    public async Task Marking_a_commit_edit_stops_the_rebase_for_the_user()
    {
        RebaseBase target = FourCommits();
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(lines => Actions(lines, RebaseTodoAction.Pick, RebaseTodoAction.Edit, RebaseTodoAction.Pick), message => message);

        InteractiveRebaseResult result = await service.StartAsync(context, target, responder, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Stopped, result.Outcome);
        Assert.Equal(RepoStateKind.Rebase, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Closing_the_todo_list_cancels_quietly_and_leaves_the_branch_and_the_state_alone()
    {
        RebaseBase target = FourCommits();
        GitObjectId head = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(_ => null, message => message);

        InteractiveRebaseResult result = await service.StartAsync(context, target, responder, CancellationToken.None);

        Assert.True(result.WasCancelled);
        Assert.Equal(head, repo.Head);
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
        Assert.Equal("main", repo.Git("branch", "--show-current"));
    }

    [Fact]
    public async Task Rebasing_from_the_root_replays_every_commit()
    {
        FourCommits();
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(lines => [lines[0], lines[2], lines[1], lines[3]], message => message);

        InteractiveRebaseResult result = await service.StartAsync(context, RebaseBase.Root, responder, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, result.Outcome);
        Assert.Equal(4, responder.TodosSeen[0].Count);
        Assert.Equal("four\ntwo\nthree\none", Subjects());
    }

    [Fact]
    public async Task A_dialog_that_breaks_surfaces_its_message_as_the_git_error()
    {
        RebaseBase target = FourCommits();
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(_ => throw new InvalidOperationException("dialog broke"), message => message);

        GitError error = await Assert.ThrowsAsync<GitError>(() => service.StartAsync(context, target, responder, CancellationToken.None));

        Assert.Equal("dialog broke", error.Message);
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task The_commit_count_and_a_commit_message_come_from_one_git_call_each()
    {
        RebaseBase target = FourCommits();
        repo.Git("commit", "--amend", "-m", "four\n\nbody text");
        RepoContext context = await ops.OpenAsync(repo);

        int count = await service.CountCommitsAsync(context, target, CancellationToken.None);
        int all = await service.CountCommitsAsync(context, RebaseBase.Root, CancellationToken.None);
        string message = await service.ReadMessageAsync(context, "HEAD", CancellationToken.None);

        Assert.Equal(3, count);
        Assert.Equal(4, all);
        Assert.Equal("four\n\nbody text", message);
    }

    private static IReadOnlyList<RebaseTodoLine> Actions(IReadOnlyList<RebaseTodoLine> lines, params RebaseTodoAction[] actions)
    {
        return lines.Select((line, index) => (RebaseTodoLine)(((RebaseTodoCommit)line) with { Action = actions[index] })).ToList();
    }

    private RebaseBase FourCommits()
    {
        GitObjectId first = repo.CommitFile("a.txt", "a\n", "one");
        repo.CommitFile("b.txt", "b\n", "two");
        repo.CommitFile("c.txt", "c\n", "three");
        repo.CommitFile("d.txt", "d\n", "four");
        return new RebaseBase(first.ToString());
    }

    private string Subjects()
    {
        return repo.Git("log", "--format=%s");
    }
}
