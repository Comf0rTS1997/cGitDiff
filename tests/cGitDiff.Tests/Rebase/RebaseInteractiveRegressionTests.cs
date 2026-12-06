using cGitDiff.Core.Merge;
using cGitDiff.Core.Rebase;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Rebase;

/// <summary>Review findings on the interactive rebase, each driven through real git and the editor handshake.</summary>
public sealed class RebaseInteractiveRegressionTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly RebaseTestEditor editor = new();
    private readonly RebaseInteractiveService service;

    public RebaseInteractiveRegressionTests()
    {
        service = new RebaseInteractiveService(ops.Context.Clients, ops.Runner, new RebaseTodoService(), editor.Options);
    }

    public void Dispose()
    {
        editor.Dispose();
        repo.Dispose();
    }

    [Fact]
    public async Task A_reword_typed_in_the_dialog_survives_a_stop_at_an_edit_row_and_applies_after_continue()
    {
        RebaseBase target = Commits();
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(
            lines => Apply(lines, ("two", RebaseTodoAction.Edit, null), ("three", RebaseTodoAction.Reword, "three, reworded\n\nWith details.")),
            message => message);

        InteractiveRebaseResult stopped = await service.StartAsync(context, target, responder, CancellationToken.None);
        Assert.Equal(MergeOperationOutcome.Stopped, stopped.Outcome);
        Assert.True(service.IsInteractive(context));
        var later = RebaseScriptedResponder.KeepEverything();
        InteractiveRebaseResult done = await service.ContinueAsync(context, later, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, done.Outcome);
        Assert.Equal("four\nthree, reworded\ntwo\none", Subjects());
        Assert.Equal("three, reworded\n\nWith details.", repo.Git("log", "-1", "--format=%B", "HEAD~1").Trim());
        Assert.Empty(later.MessagesSeen);
        Assert.False(service.IsInteractive(context));
    }

    [Fact]
    public async Task A_squash_after_a_stop_still_asks_for_the_joined_message_when_the_rebase_continues()
    {
        RebaseBase target = Commits();
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(lines => Apply(lines, ("two", RebaseTodoAction.Edit, null), ("four", RebaseTodoAction.Squash, null)), message => message);
        await service.StartAsync(context, target, responder, CancellationToken.None);
        var later = new RebaseScriptedResponder(lines => lines, _ => "three and four\n");

        InteractiveRebaseResult done = await service.ContinueAsync(context, later, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, done.Outcome);
        Assert.Single(later.MessagesSeen);
        Assert.Equal("three and four\ntwo\none", Subjects());
    }

    [Fact]
    public async Task Cancelling_the_squash_message_after_a_stop_leaves_the_rebase_stopped_and_not_failed()
    {
        RebaseBase target = Commits();
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(lines => Apply(lines, ("two", RebaseTodoAction.Edit, null), ("four", RebaseTodoAction.Squash, null)), message => message);
        await service.StartAsync(context, target, responder, CancellationToken.None);

        InteractiveRebaseResult result = await service.ContinueAsync(context, new RebaseScriptedResponder(lines => lines, _ => null), CancellationToken.None);

        Assert.True(result.WasCancelled);
        Assert.Equal(RepoStateKind.Rebase, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task A_reword_survives_a_conflict_stop_and_applies_after_the_conflict_is_resolved()
    {
        repo.CommitFile("a.txt", "1\n", "one");
        RebaseBase target = new(repo.Head.ToString());
        repo.CommitFile("a.txt", "2\n", "two");
        repo.CommitFile("a.txt", "3\n", "three");
        repo.CommitFile("d.txt", "d\n", "four");
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(
            lines => [lines[1], WithAction(lines[0], RebaseTodoAction.Drop), Apply([lines[2]], ("four", RebaseTodoAction.Reword, "four, reworded"))[0]],
            message => message);

        InteractiveRebaseResult stopped = await service.StartAsync(context, target, responder, CancellationToken.None);
        Assert.Equal(MergeOperationOutcome.Stopped, stopped.Outcome);
        File.WriteAllText(Path.Combine(repo.Path, "a.txt"), "3\n");
        repo.Git("add", "a.txt");
        InteractiveRebaseResult done = await service.ContinueAsync(context, RebaseScriptedResponder.KeepEverything(), CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, done.Outcome);
        Assert.Equal("four, reworded\nthree\none", Subjects());
    }

    [Fact]
    public async Task Skipping_a_conflicting_commit_goes_on_with_the_same_editors()
    {
        repo.CommitFile("a.txt", "1\n", "one");
        RebaseBase target = new(repo.Head.ToString());
        repo.CommitFile("a.txt", "2\n", "two");
        repo.CommitFile("a.txt", "3\n", "three");
        repo.CommitFile("d.txt", "d\n", "four");
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(lines => [lines[1], lines[0], Apply([lines[2]], ("four", RebaseTodoAction.Reword, "four, reworded"))[0]], message => message);
        InteractiveRebaseResult stopped = await service.StartAsync(context, target, responder, CancellationToken.None);
        Assert.Equal(MergeOperationOutcome.Stopped, stopped.Outcome);

        InteractiveRebaseResult skipped = await service.SkipAsync(context, RebaseScriptedResponder.KeepEverything(), CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, skipped.Outcome);
        Assert.Equal("four, reworded\ntwo\none", Subjects());
    }

    [Fact]
    public async Task Two_commits_with_the_same_subject_keep_their_own_messages_when_one_is_squashed_and_one_reworded()
    {
        repo.CommitFile("a.txt", "a\n", "one");
        RebaseBase target = new(repo.Head.ToString());
        repo.CommitFile("b.txt", "b\n", "WIP");
        repo.CommitFile("c.txt", "c\n", "fix");
        repo.CommitFile("d.txt", "d\n", "WIP");
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(
            lines => Apply(lines, ("WIP", RebaseTodoAction.Pick, null), ("fix", RebaseTodoAction.Squash, null), ("WIP", RebaseTodoAction.Reword, "D new message")),
            _ => "B and C joined\n");

        InteractiveRebaseResult result = await service.StartAsync(context, target, responder, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, result.Outcome);
        Assert.Equal("D new message\nB and C joined\none", Subjects());
        Assert.Single(responder.MessagesSeen);
    }

    [Fact]
    public async Task With_commit_verbose_the_squash_dialog_and_the_final_message_hold_no_diff()
    {
        repo.Git("config", "commit.verbose", "true");
        RebaseBase target = Commits();
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(lines => Apply(lines, ("two", RebaseTodoAction.Pick, null), ("three", RebaseTodoAction.Squash, null), ("four", RebaseTodoAction.Pick, null)), message => message);

        await service.StartAsync(context, target, responder, CancellationToken.None);

        string seen = Assert.Single(responder.MessagesSeen);
        Assert.DoesNotContain("diff --git", seen);
        Assert.DoesNotContain("diff --git", repo.Git("log", "-2", "--format=%B"));
    }

    [Theory]
    [InlineData(";")]
    [InlineData("auto")]
    public async Task A_configured_comment_character_neither_floods_the_todo_nor_eats_hash_lines_of_a_message(string commentChar)
    {
        repo.CommitFile("a.txt", "a\n", "one");
        RebaseBase target = new(repo.Head.ToString());
        repo.CommitFile("b.txt", "b\n", "two\n\n# Heading\nbody");
        repo.CommitFile("c.txt", "c\n", "three");
        repo.Git("config", "core.commentChar", commentChar);
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(lines => Apply(lines, ("two", RebaseTodoAction.Pick, null), ("three", RebaseTodoAction.Squash, null)), message => message);

        InteractiveRebaseResult result = await service.StartAsync(context, target, responder, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, result.Outcome);
        Assert.Equal(2, responder.TodosSeen[0].Count);
        Assert.Contains("# Heading", Assert.Single(responder.MessagesSeen));
        Assert.Contains("# Heading", repo.Git("log", "-1", "--format=%B"));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(";", ";")]
    [InlineData("auto", "auto")]
    public async Task The_comment_character_is_read_from_the_repository_configuration(string? configured, string? expected)
    {
        repo.CommitFile("a.txt", "a\n", "one");

        if (configured is not null)
        {
            repo.Git("config", "core.commentChar", configured);
        }

        RebaseCommentSyntax syntax = await service.ReadCommentSyntaxAsync(await ops.OpenAsync(repo), CancellationToken.None);

        Assert.Equal(expected, syntax.Configured);
    }

    [Fact]
    public async Task The_comment_string_wins_over_the_comment_character()
    {
        repo.CommitFile("a.txt", "a\n", "one");
        repo.Git("config", "core.commentChar", ";");
        repo.Git("config", "core.commentString", "//");

        RebaseCommentSyntax syntax = await service.ReadCommentSyntaxAsync(await ops.OpenAsync(repo), CancellationToken.None);

        Assert.Equal("//", syntax.Configured);
    }

    private static IReadOnlyList<RebaseTodoLine> Apply(IReadOnlyList<RebaseTodoLine> lines, params (string Subject, RebaseTodoAction Action, string? Message)[] changes)
    {
        var pending = changes.ToList();
        var result = new List<RebaseTodoLine>();

        foreach (var line in lines)
        {
            var change = line is RebaseTodoCommit commit ? pending.FindIndex(candidate => candidate.Subject == commit.Subject) : -1;

            if (change < 0)
            {
                result.Add(line);
                continue;
            }

            result.Add(((RebaseTodoCommit)line) with { Action = pending[change].Action, NewMessage = pending[change].Message });
            pending.RemoveAt(change);
        }

        return result;
    }

    private static RebaseTodoLine WithAction(RebaseTodoLine line, RebaseTodoAction action)
    {
        return ((RebaseTodoCommit)line) with { Action = action };
    }

    private RebaseBase Commits()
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
