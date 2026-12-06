using cGitDiff.Core.Merge;
using cGitDiff.Core.Rebase;
using cGitDiff.Core.Repo;
using cGitDiff.Rebase;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Rebase;

public sealed class RebaseContinuationTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly RebaseTestEditor editor = new();
    private readonly RebaseScriptedDialogService dialogs = new();
    private readonly RebaseInteractiveService service;
    private readonly RebaseContinuation continuation;

    public RebaseContinuationTests()
    {
        var todos = new RebaseTodoService();
        service = new RebaseInteractiveService(ops.Context.Clients, ops.Runner, todos, editor.Options);
        continuation = new RebaseContinuation(service, ops.Merges, todos, dialogs, new FakeUiDispatcher());
    }

    public void Dispose()
    {
        editor.Dispose();
        repo.Dispose();
    }

    [Fact]
    public async Task Continuing_a_stopped_interactive_rebase_asks_for_the_squash_message_in_the_dialog_and_applies_it()
    {
        RepoContext context = await StopAtEditAsync();
        dialogs.OnCustom = request => Assert.IsType<RebaseMessageDialogViewModel>(request.Content).Text = "three and four joined";

        MergeOperationOutcome outcome = await continuation.ContinueAsync(context, RepoStateKind.Rebase, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal("three and four joined\ntwo\none", repo.Git("log", "--format=%s"));
        Assert.Equal("Commit message", Assert.Single(dialogs.Customs).Title);
    }

    [Fact]
    public async Task Cancelling_the_message_on_continue_reports_the_rebase_as_still_stopped()
    {
        RepoContext context = await StopAtEditAsync();
        dialogs.CustomResult = false;

        MergeOperationOutcome outcome = await continuation.ContinueAsync(context, RepoStateKind.Rebase, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Stopped, outcome);
        Assert.Equal(RepoStateKind.Rebase, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task A_rebase_that_was_not_interactive_and_other_operations_go_through_the_merge_service()
    {
        repo.CommitFile("a.txt", "base\n", "base");
        repo.CheckoutNew("side");
        repo.CommitFile("a.txt", "side\n", "side");
        repo.Checkout("main");
        repo.CommitFile("a.txt", "main\n", "main");
        Assert.NotEqual(0, repo.Merge("side", true).ExitCode);
        File.WriteAllText(Path.Combine(repo.Path, "a.txt"), "resolved\n");
        repo.Git("add", "a.txt");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await continuation.ContinueAsync(context, RepoStateKind.Merge, CancellationToken.None);

        Assert.False(service.IsInteractive(context));
        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Empty(dialogs.Customs);
    }

    [Fact]
    public async Task A_skip_in_an_operation_that_was_not_an_interactive_rebase_goes_through_the_merge_service()
    {
        repo.CommitFile("a.txt", "base\n", "base");
        repo.CheckoutNew("side");
        GitObjectId pick = repo.CommitFile("a.txt", "side\n", "side");
        repo.Checkout("main");
        GitObjectId before = repo.CommitFile("a.txt", "main\n", "main");
        repo.TryGitWithInput(repo.Path, null, "cherry-pick", pick.ToString());
        RepoContext context = await ops.OpenAsync(repo);
        Assert.Equal(RepoStateKind.CherryPick, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);

        await continuation.SkipAsync(context, RepoStateKind.CherryPick, CancellationToken.None);

        Assert.False(service.IsInteractive(context));
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
        Assert.Equal(before, repo.Head);
        Assert.Empty(dialogs.Customs);
    }

    private async Task<RepoContext> StopAtEditAsync()
    {
        GitObjectId first = repo.CommitFile("a.txt", "a\n", "one");
        repo.CommitFile("b.txt", "b\n", "two");
        repo.CommitFile("c.txt", "c\n", "three");
        repo.CommitFile("d.txt", "d\n", "four");
        RepoContext context = await ops.OpenAsync(repo);
        var responder = new RebaseScriptedResponder(
            lines => [WithAction(lines[0], RebaseTodoAction.Edit), lines[1], WithAction(lines[2], RebaseTodoAction.Squash)],
            message => message);

        InteractiveRebaseResult stopped = await service.StartAsync(context, new RebaseBase(first.ToString()), responder, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Stopped, stopped.Outcome);
        return context;
    }

    private static RebaseTodoLine WithAction(RebaseTodoLine line, RebaseTodoAction action)
    {
        return ((RebaseTodoCommit)line) with { Action = action };
    }
}
