using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Operations;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.App;

public sealed class OperationRunnerTests
{
    private const string LocalChangesStderr = "error: Your local changes to the following files would be overwritten by checkout:\n\ta.txt\nPlease commit your changes or stash them before you switch branches.\nAborting";

    private readonly FakeWorkspace workspace = new();
    private readonly FakeDialogService dialogs = new();
    private readonly FakeToastService toasts = new();
    private readonly FakeAutostash autostash = new();
    private readonly OperationRunner runner;

    public OperationRunnerTests()
    {
        workspace.Focus(FakeWorkspace.MakeRepo("repo"));
        runner = new OperationRunner(workspace, dialogs, toasts, autostash, new FakeUiDispatcher());
    }

    [Fact]
    public async Task ASuccessfulRun_ReturnsTheValue_AndRefreshesWithTheRequestedFlags()
    {
        var result = await runner.RunAsync(new OperationRequest<int>("Fetch", (_, _) => Task.FromResult(7), RepoChangeFlags.Refs));

        Assert.True(result.IsSuccess);
        Assert.Equal(7, result.Value);
        Assert.Equal([RepoChangeFlags.Refs], workspace.Refreshes);
        Assert.Empty(dialogs.Errors);
        Assert.Null(runner.Current);
    }

    [Fact]
    public async Task ASuccessfulRun_ShowsNoToastOfItsOwn_SoTheCallerThatAsksForUndoIsTheOnlyOne()
    {
        await runner.RunAsync(new OperationRequest<int>("Rebasing onto abc1234", (_, _) => Task.FromResult(1), RepoChangeFlags.All));

        Assert.Empty(toasts.Toasts);
        Assert.Empty(toasts.ActionToasts);
        Assert.Empty(toasts.RichToasts);
    }

    [Fact]
    public async Task WhileRunning_CurrentShowsTheLabelAndTheReportedProgress()
    {
        var release = new TaskCompletionSource<int>();
        var request = new OperationRequest<int>(
            "Pull",
            async (progress, _) =>
            {
                progress.Report(new GitProgress("Receiving objects", 40, 4, 10));
                return await release.Task;
            },
            RepoChangeFlags.All);

        var running = runner.RunAsync(request);

        Assert.NotNull(runner.Current);
        Assert.Equal("Pull", runner.Current.Label);
        Assert.Equal("Receiving objects", runner.Current.Phase);
        Assert.Equal(40, runner.Current.Percent);
        Assert.False(runner.Current.IsIndeterminate);
        release.SetResult(1);
        await running;
        Assert.Null(runner.Current);
    }

    [Fact]
    public async Task ACancel_EndsTheRunAsCancelled_WithAToast_AndStillRefreshes()
    {
        var request = new OperationRequest<int>(
            "Clone",
            async (_, token) =>
            {
                await Task.Delay(Timeout.Infinite, token);
                return 0;
            },
            RepoChangeFlags.All);

        var running = runner.RunAsync(request);
        runner.Current!.CancelCommand.Execute(null);
        var result = await running;

        Assert.Equal(OperationStatus.Cancelled, result.Status);
        Assert.Contains("Clone", Assert.Single(toasts.Toasts).Text);
        Assert.Single(workspace.Refreshes);
    }

    [Fact]
    public async Task AGitFailure_ShowsTheErrorDialogWithStderr_AndReturnsFailed()
    {
        var error = new GitError(["push", "origin"], 1, "fatal: remote hung up\nmore detail");

        var result = await runner.RunAsync(new OperationRequest<int>("Push", (_, _) => Task.FromException<int>(error), RepoChangeFlags.Refs));

        Assert.Equal(OperationStatus.Failed, result.Status);
        Assert.Same(error, result.Error);
        var dialog = Assert.Single(dialogs.Errors);
        Assert.Equal("Push failed", dialog.Title);
        Assert.Equal("remote hung up", dialog.Message);
        Assert.Contains("git push origin", dialog.Details);
        Assert.Contains("more detail", dialog.Details);
        Assert.Single(workspace.Refreshes);
    }

    [Fact]
    public async Task ABugException_IsNotSwallowed_AndStillCleansUp()
    {
        var request = new OperationRequest<int>("Boom", (_, _) => throw new InvalidOperationException("bug"), RepoChangeFlags.All);

        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RunAsync(request));

        Assert.Null(runner.Current);
        Assert.Empty(dialogs.Errors);
        Assert.Single(workspace.Refreshes);
    }

    [Fact]
    public async Task LocalChangesRefusal_OffersAutostash_AndRunsAgainInsideIt()
    {
        var calls = 0;
        var request = new OperationRequest<string>(
            "Checkout",
            (_, _) =>
            {
                calls++;
                return calls == 1 ? Task.FromException<string>(new GitError(["checkout", "x"], 1, LocalChangesStderr)) : Task.FromResult("done");
            },
            RepoChangeFlags.All)
        {
            OfferAutostash = true,
        };

        var result = await runner.RunAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal("done", result.Value);
        Assert.Equal(2, calls);
        Assert.Equal(1, autostash.Runs);
        Assert.Equal("Stash, run, restore", Assert.Single(dialogs.Confirms).ConfirmText);
        Assert.Empty(dialogs.Errors);
    }

    [Fact]
    public async Task AStashKeptForAnUnfinishedOperation_IsASuccessWithTheValue_AndATextNotAnErrorDialog()
    {
        autostash.Outcome = StashAutostashOutcome.KeptForUnfinishedOperation;
        var calls = 0;
        var request = new OperationRequest<string>(
            "Pull",
            (_, _) =>
            {
                calls++;
                return calls == 1 ? Task.FromException<string>(new GitError(["pull"], 1, LocalChangesStderr)) : Task.FromResult("stopped");
            },
            RepoChangeFlags.All)
        {
            OfferAutostash = true,
        };

        var result = await runner.RunAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal("stopped", result.Value);
        Assert.Empty(dialogs.Errors);
        Assert.Contains(toasts.Toasts, toast => toast.Kind == ToastKind.Info && toast.Text.Contains("kept in the stash list", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DecliningTheAutostash_EndsTheRunAsCancelled_WithoutRunningAgain()
    {
        dialogs.ConfirmResult = false;
        var calls = 0;
        var request = new OperationRequest<string>(
            "Checkout",
            (_, _) =>
            {
                calls++;
                return Task.FromException<string>(new GitError(["checkout", "x"], 1, LocalChangesStderr));
            },
            RepoChangeFlags.All)
        {
            OfferAutostash = true,
        };

        var result = await runner.RunAsync(request);

        Assert.Equal(OperationStatus.Cancelled, result.Status);
        Assert.Equal(1, calls);
        Assert.Equal(0, autostash.Runs);
    }

    [Fact]
    public async Task WithoutAnAvailableAutostash_TheRefusalIsJustAnError()
    {
        autostash.IsAvailable = false;
        var request = new OperationRequest<string>(
            "Checkout",
            (_, _) => Task.FromException<string>(new GitError(["checkout", "x"], 1, LocalChangesStderr)),
            RepoChangeFlags.All)
        {
            OfferAutostash = true,
        };

        var result = await runner.RunAsync(request);

        Assert.Equal(OperationStatus.Failed, result.Status);
        Assert.Empty(dialogs.Confirms);
        Assert.Single(dialogs.Errors);
    }

    [Fact]
    public async Task AnOtherGitFailure_DoesNotOfferTheAutostash()
    {
        var request = new OperationRequest<string>(
            "Checkout",
            (_, _) => Task.FromException<string>(new GitError(["checkout", "x"], 1, "fatal: invalid reference: nope")),
            RepoChangeFlags.All)
        {
            OfferAutostash = true,
        };

        await runner.RunAsync(request);

        Assert.Empty(dialogs.Confirms);
        Assert.Single(dialogs.Errors);
    }

    [Fact]
    public async Task TwoOverlappingRuns_ShowTheLatestAndFallBackToTheEarlierOne()
    {
        var first = new TaskCompletionSource<int>();
        var second = new TaskCompletionSource<int>();
        var one = runner.RunAsync(new OperationRequest<int>("One", (_, _) => first.Task, RepoChangeFlags.None));
        var two = runner.RunAsync(new OperationRequest<int>("Two", (_, _) => second.Task, RepoChangeFlags.None));

        Assert.Equal("Two", runner.Current!.Label);
        second.SetResult(2);
        await two;
        Assert.Equal("One", runner.Current!.Label);
        first.SetResult(1);
        await one;
        Assert.Null(runner.Current);
    }

    [Theory]
    [InlineData("error: Your local changes to the following files would be overwritten by merge:", true)]
    [InlineData("error: cannot pull with rebase: You have unstaged changes.", true)]
    [InlineData("fatal: not a git repository", false)]
    public void TheTrigger_RecognizesTheRefusalsAStashFixes(string stderr, bool expected)
    {
        Assert.Equal(expected, OperationAutostashTrigger.IsLocalChangesRefusal(new GitError(["x"], 1, stderr)));
    }

    [Fact]
    public async Task TheRefresh_IsRequestedBeforeTheErrorDialogOpens_AndOnlyOnce()
    {
        var refreshesWhenTheDialogOpened = -1;
        dialogs.OnError = _ => refreshesWhenTheDialogOpened = workspace.Refreshes.Count;

        await runner.RunAsync(new OperationRequest<int>("Push", (_, _) => throw new GitError(["push"], 1, "fatal: nope"), RepoChangeFlags.Refs));

        Assert.Equal(1, refreshesWhenTheDialogOpened);
        Assert.Equal([RepoChangeFlags.Refs], workspace.Refreshes);
    }

    [Fact]
    public async Task AnErrorDialog_OpensAfterTheOperationLeftTheStatusBar()
    {
        OperationState? shownDuringDialog = new OperationState("sentinel", () =>
        {
        });
        dialogs.OnError = _ => shownDuringDialog = runner.Current;

        await runner.RunAsync(new OperationRequest<int>("Push", (_, _) => throw new GitError(["push"], 1, "fatal: nope"), RepoChangeFlags.Refs));

        Assert.Single(dialogs.Errors);
        Assert.Null(shownDuringDialog);
    }

    [Fact]
    public async Task TheAutostash_RunsOnTheRepositoryTheOperationStartedOn_EvenAfterTheFocusMoved()
    {
        var original = workspace.Repo!;
        var attempts = 0;
        var request = new OperationRequest<int>(
            "Checkout",
            (_, _) =>
            {
                if (attempts++ == 0)
                {
                    workspace.Focus(FakeWorkspace.MakeRepo("other"));
                    throw new GitError(["checkout"], 1, LocalChangesStderr);
                }

                return Task.FromResult(1);
            },
            RepoChangeFlags.All) { OfferAutostash = true };

        var result = await runner.RunAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal([original], autostash.Repos);
    }

    [Fact]
    public async Task ARequestThatNamesItsRepository_IsStashedThere()
    {
        var named = FakeWorkspace.MakeRepo("named");
        var attempts = 0;
        var request = new OperationRequest<int>("Pull", (_, _) => attempts++ == 0 ? throw new GitError(["pull"], 1, LocalChangesStderr) : Task.FromResult(1), RepoChangeFlags.All)
        {
            OfferAutostash = true,
            Repo = named,
        };

        await runner.RunAsync(request);

        Assert.Equal([named], autostash.Repos);
    }

    [Fact]
    public async Task ASilentRun_ShowsNoDialogAndNoToast_WhetherItFailsOrIsCancelled()
    {
        var failing = new OperationRequest<int>("Fetch", (_, _) => throw new GitError(["fetch"], 128, "fatal: unable to access"), RepoChangeFlags.Refs) { Silent = true };

        var failed = await runner.RunAsync(failing);

        Assert.Equal(OperationStatus.Failed, failed.Status);
        Assert.Empty(dialogs.Errors);
        Assert.Empty(toasts.Toasts);
        Assert.Contains("unable to access", failed.Error!.Message);

        var cancelling = new OperationRequest<int>(
            "Fetch",
            async (_, token) =>
            {
                await Task.Delay(Timeout.Infinite, token);
                return 0;
            },
            RepoChangeFlags.Refs) { Silent = true };
        var running = runner.RunAsync(cancelling);
        runner.Current!.CancelCommand.Execute(null);
        var cancelled = await running;

        Assert.Equal(OperationStatus.Cancelled, cancelled.Status);
        Assert.Empty(toasts.Toasts);
    }
}
