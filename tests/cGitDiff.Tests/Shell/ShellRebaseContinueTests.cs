using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Rebase;
using cGitDiff.Core.Repo;
using cGitDiff.Operations;
using cGitDiff.Rebase;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Ops;
using cGitDiff.Tests.Rebase;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Shell;

/// <summary>The InfoBar's Continue and Skip run an interactive rebase through the editors, so reword messages typed before a stop still apply.</summary>
public sealed class ShellRebaseContinueTests : IDisposable
{
    private readonly ShellTestHost host = new();
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly RebaseTestEditor editor = new();
    private readonly ServiceProvider services = new ServiceCollection().BuildServiceProvider();
    private readonly RebaseInteractiveService rebases;
    private readonly ShellRepoStateBarSource source;

    public ShellRebaseContinueTests()
    {
        var todos = new RebaseTodoService();
        rebases = new RebaseInteractiveService(ops.Context.Clients, ops.Runner, todos, editor.Options);
        var continuation = new RebaseContinuation(rebases, ops.Merges, todos, host.Dialogs, new FakeUiDispatcher());
        var runner = new OperationRunner(host.Workspace, host.Dialogs, host.Toasts, new FakeAutostash(), new FakeUiDispatcher());
        source = new ShellRepoStateBarSource(host.Monitor, ops.Merges, continuation, new FakeNavigator(), runner, host.Dialogs, host.Toasts, services, new FakeUiDispatcher(), host.Sync, new cGitDiff.Tests.Pickers.FakeWorktreeService());
    }

    public void Dispose()
    {
        source.Dispose();
        editor.Dispose();
        services.Dispose();
        repo.Dispose();
        host.Dispose();
    }

    [Fact]
    public async Task Continue_from_the_info_bar_applies_the_reword_typed_before_the_rebase_stopped_at_an_edit()
    {
        GitObjectId first = repo.CommitFile("a.txt", "a\n", "one");
        repo.CommitFile("b.txt", "b\n", "two");
        repo.CommitFile("c.txt", "c\n", "three");
        repo.CommitFile("d.txt", "d\n", "four");
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(
            lines => Apply(lines, ("two", RebaseTodoAction.Edit, null), ("three", RebaseTodoAction.Reword, "three, reworded\n\nWith details.")),
            message => message);
        InteractiveRebaseResult stopped = await rebases.StartAsync(context, new RebaseBase(first.ToString()), responder, CancellationToken.None);
        Assert.Equal(MergeOperationOutcome.Stopped, stopped.Outcome);
        host.Workspace.Focus(context);

        ShellStateBarAction continueAction = await ContinueActionAsync(context);
        await ((IAsyncRelayCommand)continueAction.Command).ExecuteAsync(null);

        Assert.Equal("four\nthree, reworded\ntwo\none", repo.Git("log", "--format=%s"));
        Assert.Equal("three, reworded\n\nWith details.", repo.Git("log", "-1", "--format=%B", "HEAD~1").Trim());
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
        Assert.Empty(host.Dialogs.Errors);
    }

    [Fact]
    public async Task Skip_from_the_info_bar_goes_on_with_the_editors_and_the_stored_reword()
    {
        repo.CommitFile("a.txt", "1\n", "one");
        var target = new RebaseBase(repo.Head.ToString());
        repo.CommitFile("a.txt", "2\n", "two");
        repo.CommitFile("a.txt", "3\n", "three");
        repo.CommitFile("d.txt", "d\n", "four");
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(
            lines => [lines[1], lines[0], Apply([lines[2]], ("four", RebaseTodoAction.Reword, "four, reworded"))[0]],
            message => message);
        InteractiveRebaseResult stopped = await rebases.StartAsync(context, target, responder, CancellationToken.None);
        Assert.Equal(MergeOperationOutcome.Stopped, stopped.Outcome);
        host.Workspace.Focus(context);

        RepoState state = await ops.States.ReadAsync(context, CancellationToken.None);
        ShellStateBarEntry entry = Assert.Single(source.Build(Snapshot(context, state)));
        ShellStateBarAction skip = entry.Actions.Single(action => action.Label.StartsWith("Skip", StringComparison.Ordinal));
        await ((IAsyncRelayCommand)skip.Command).ExecuteAsync(null);

        Assert.Equal("four, reworded\ntwo\none", repo.Git("log", "--format=%s"));
    }

    private async Task<ShellStateBarAction> ContinueActionAsync(RepoContext context)
    {
        RepoState state = await ops.States.ReadAsync(context, CancellationToken.None);
        Assert.Equal(RepoStateKind.Rebase, state.Kind);
        ShellStateBarEntry entry = Assert.Single(source.Build(Snapshot(context, state)));
        return entry.Actions.Single(action => action.Label == "Continue");
    }

    private static ShellRepoSnapshot Snapshot(RepoContext context, RepoState state)
    {
        return new ShellRepoSnapshot(context, "main", null, 0, 0, 0, [], state, null, []);
    }

    private static IReadOnlyList<RebaseTodoLine> Apply(IReadOnlyList<RebaseTodoLine> lines, params (string Subject, RebaseTodoAction Action, string? Message)[] changes)
    {
        var pending = changes.ToList();
        var result = new List<RebaseTodoLine>();

        foreach (RebaseTodoLine line in lines)
        {
            int change = line is RebaseTodoCommit commit ? pending.FindIndex(candidate => candidate.Subject == commit.Subject) : -1;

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
}
