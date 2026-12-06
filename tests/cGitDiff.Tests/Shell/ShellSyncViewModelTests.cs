using cGitDiff.AppModes;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Operations;
using cGitDiff.Settings;
using cGitDiff.Safety;
using cGitDiff.Tests.App;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Shell;

public sealed class ShellSyncViewModelTests : IDisposable
{
    private readonly ShellTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    private cGitDiff.Shell.ShellSyncViewModel Sync => host.Sync;

    [Fact]
    public void WithoutARepository_EveryButtonIsOff_AndSaysWhy()
    {
        Assert.False(Sync.CanFetch);
        Assert.False(Sync.CanPull);
        Assert.False(Sync.CanPush);
        Assert.Contains("Open a repository first", Sync.PullButtonToolTip);
    }

    [Fact]
    public void ABranchWithAnUpstream_EnablesAllThree_AndShowsTheBehindAndAheadBadges()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 2, 3));

        Assert.True(Sync.CanFetch);
        Assert.True(Sync.CanPull);
        Assert.True(Sync.CanPush);
        Assert.Equal(3, Sync.Behind);
        Assert.Equal(2, Sync.Ahead);
        Assert.True(Sync.HasBehind);
        Assert.True(Sync.HasAhead);
        Assert.False(Sync.ShowUnpublishedDot);
        Assert.Contains("origin/main", Sync.PullButtonToolTip);
        Assert.Contains("3 behind", Sync.PullButtonToolTip);
        Assert.Contains("2 ahead", Sync.PushButtonToolTip);
    }

    [Fact]
    public void ThePullMenu_ShowsAnIconPerMode_AndThePushMenuLeavesTheShortcutToTheButton()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 1));

        var pull = Sync.BuildPullMenu().Where(item => item.CommandParameter is SyncPullMode).ToList();
        var push = Sync.BuildPushMenu();

        Assert.Equal(3, pull.Select(item => item.Icon).Distinct().Count());
        Assert.Null(push[0].ShortcutText);
        Assert.Equal("Force push (with lease)…", push[1].Header);
    }

    [Fact]
    public void TheChevrons_SayWhyTheyAreOff_AndOtherwiseJustNameTheirMenu()
    {
        Assert.Contains("Open a repository first", Sync.PullMenuToolTip);
        Assert.Contains("Open a repository first", Sync.PushMenuToolTip);

        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));

        Assert.Equal("Pull options", Sync.PullMenuToolTip);
        Assert.Equal("Push options", Sync.PushMenuToolTip);
    }

    [Fact]
    public void TheChevronOfAnUnpublishedBranch_SaysItCannotPull()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("feature", null, 0, 0));

        Assert.False(Sync.CanPull);
        Assert.Contains("no upstream", Sync.PullMenuToolTip);
        Assert.Equal("Push options", Sync.PushMenuToolTip);
    }

    [Fact]
    public void AnUnpublishedBranch_CannotPull_ButCanPublish_AndShowsADotOnPush()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("feature", null, 0, 0));

        Assert.False(Sync.CanPull);
        Assert.Contains("no upstream", Sync.PullButtonToolTip);
        Assert.True(Sync.CanPush);
        Assert.True(Sync.ShowUnpublishedDot);
        Assert.Contains("publish this branch to origin", Sync.PushButtonToolTip);
    }

    [Fact]
    public void AnUpstreamThatIsGone_CannotBePulled_ButTheBranchCanStillBePushed()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("feat", "origin/feat", 0, 0) with { UpstreamGone = true });

        Assert.False(Sync.CanPull);
        Assert.Contains("no longer exists on the server", Sync.PullButtonToolTip);
        Assert.True(Sync.CanPush);
    }

    [Fact]
    public void ADetachedHead_CannotPushOrPull()
    {
        host.Monitor.Set(ShellSnapshots.Detached());

        Assert.False(Sync.CanPush);
        Assert.False(Sync.CanPull);
        Assert.Contains("detached", Sync.PushButtonToolTip);
    }

    [Fact]
    public void ARepositoryWithoutARemote_CannotFetchOrPublish()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("main", null, 0, 0) with { Remotes = [] });

        Assert.False(Sync.CanFetch);
        Assert.False(Sync.CanPush);
        Assert.Contains("no remote", Sync.FetchButtonToolTip);
    }

    [Fact]
    public void WhileBisecting_EveryButtonIsOff_WithTheGateReason()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));
        host.Gate.SetMode(AppMode.Bisect);

        Assert.False(Sync.CanFetch);
        Assert.False(Sync.CanPull);
        Assert.False(Sync.CanPush);
        Assert.Contains(AppModeGate.BisectDisabledReason, Sync.FetchButtonToolTip);
    }

    [Fact]
    public void AnOperationInProgress_BlocksPull()
    {
        host.Monitor.Set(ShellSnapshots.InProgress(RepoStateKind.Rebase, 1, 3));

        Assert.False(Sync.CanPull);
        Assert.Contains("operation in progress", Sync.PullButtonToolTip);
    }

    [Fact]
    public async Task Fetch_UsesThePruneSetting_AndFetchesAllRemotes()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));

        await Sync.FetchCommand.ExecuteAsync(null);
        host.Settings.Store.Update<SettingsGit>(current => current with { PruneOnFetch = false });
        await Sync.FetchCommand.ExecuteAsync(null);

        Assert.Equal([new SyncFetchRequest(null, true), new SyncFetchRequest(null, false)], host.SyncService.Fetches);
        Assert.Contains(RepoChangeFlags.Refs, host.Workspace.Refreshes);
    }

    [Fact]
    public async Task Pull_UsesTheDefaultFromTheGitSettings_AndTheMenuModeOverridesIt()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 1));

        await Sync.PullCommand.ExecuteAsync(null);
        host.Settings.Store.Update<SettingsGit>(current => current with { PullDefault = SyncPullMode.Rebase });
        await Sync.PullCommand.ExecuteAsync(null);
        await Sync.PullWithModeCommand.ExecuteAsync(SyncPullMode.Merge);

        Assert.Equal([SyncPullMode.FfOnly, SyncPullMode.Rebase, SyncPullMode.Merge], host.SyncService.Pulls.Select(pull => pull.Mode));
    }

    [Theory]
    [InlineData(MergeOperationOutcome.Stopped, ToastKind.Warning, "conflicts")]
    [InlineData(MergeOperationOutcome.NothingToDo, ToastKind.Info, "up to date")]
    [InlineData(MergeOperationOutcome.Completed, ToastKind.Success, "Pulled")]
    public async Task Pull_TellsHowItEnded(MergeOperationOutcome outcome, ToastKind kind, string text)
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 1));
        host.SyncService.PullOutcome = outcome;

        await Sync.PullCommand.ExecuteAsync(null);

        var toast = Assert.Single(host.Toasts.Toasts);
        Assert.Equal(kind, toast.Kind);
        Assert.Contains(text, toast.Text);
    }

    [Fact]
    public async Task WhileAPullMerges_CancelIsOffWithTheReason_AndWhileItFetchesCancelWorks()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 1));
        var merging = new TaskCompletionSource();
        host.SyncService.PullBehavior = async (request, token) =>
        {
            request.Phases!.Report(SyncPullPhase.Fetching);
            await WaitForAsync(() => host.StatusBar.Runner.Current is { CanCancel: true });
            request.Phases.Report(SyncPullPhase.Integrating);
            await merging.Task;
            return MergeOperationOutcome.Completed;
        };

        var pull = Sync.PullCommand.ExecuteAsync(null);
        await WaitForAsync(() => host.StatusBar.Runner.Current is { CanCancel: false });
        var state = host.StatusBar.Runner.Current!;

        Assert.False(state.CancelCommand.CanExecute(null));
        Assert.Equal(SyncPullPhaseCancel.IntegratingReason, state.CancelToolTip);

        merging.SetResult();
        await pull;
        Assert.Null(host.StatusBar.Runner.Current);
    }

    [Fact]
    public async Task ACancelledPull_ToastsWhatLanded_InsteadOfTheGenericText()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 1));
        host.SyncService.PullBehavior = async (request, token) =>
        {
            request.Phases!.Report(SyncPullPhase.Fetching);
            await Task.Delay(Timeout.Infinite, token).ContinueWith(static _ => 0, TaskScheduler.Default);
            throw new SyncPullCancelledException(true);
        };

        var pull = Sync.PullCommand.ExecuteAsync(null);
        await WaitForAsync(() => host.StatusBar.Runner.Current is not null);
        var state = host.StatusBar.Runner.Current!;
        state.CancelCommand.Execute(null);
        await pull;

        Assert.Equal(OperationState.CancellingText, state.Phase);
        Assert.False(state.CancelCommand.CanExecute(null));
        var toast = Assert.Single(host.Toasts.Toasts);
        Assert.Equal(ToastKind.Info, toast.Kind);
        Assert.Contains("already updated the upstream branch", toast.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("was cancelled.", toast.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACancelWithoutADetail_KeepsTheGenericText()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 1));
        host.SyncService.PullBehavior = async (request, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return MergeOperationOutcome.Completed;
        };

        var pull = Sync.PullCommand.ExecuteAsync(null);
        await WaitForAsync(() => host.StatusBar.Runner.Current is not null);
        host.StatusBar.Runner.Current!.CancelCommand.Execute(null);
        await pull;

        Assert.Equal("Pull was cancelled.", Assert.Single(host.Toasts.Toasts).Text);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 500 && !condition(); attempt++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    [Fact]
    public async Task Push_OfAnUnpublishedBranch_SetsTheUpstream()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("feature", null, 0, 0));

        await Sync.PushCommand.ExecuteAsync(null);

        Assert.Equal([new SyncPushRequest("origin", "feature", true, false, false)], host.SyncService.Pushes);
    }

    [Fact]
    public async Task Push_OfAPublishedBranch_DoesNotTouchTheUpstream_AndPushTagsAsksForTags()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("feature", "origin/feature", 1, 0));

        await Sync.PushCommand.ExecuteAsync(null);
        await Sync.PushTagsCommand.ExecuteAsync(null);

        Assert.Equal([new SyncPushRequest("origin", "feature", false, false, false), SyncPushRequest.ForTags("origin")], host.SyncService.Pushes);
    }

    [Fact]
    public async Task PushAllTags_PushesOnlyTheTags_AndNeverPublishesTheBranch()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("feature", null, 0, 0));

        await Sync.PushTagsCommand.ExecuteAsync(null);

        var request = Assert.Single(host.SyncService.Pushes);
        Assert.True(request.TagsOnly);
        Assert.False(request.SetUpstream);
        Assert.False(request.ForceWithLease);
        Assert.Equal(string.Empty, request.Branch);
        Assert.Contains("tags", Assert.Single(host.Toasts.Toasts).Text);
    }

    [Fact]
    public async Task PushAllTags_WorksOnADetachedHead_BecauseTagsBelongToNoBranch()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.Detached());

        Assert.False(Sync.CanPush);
        Assert.True(Sync.CanPushTags);
        Assert.True(Sync.CanOpenPushMenu);
        await Sync.PushTagsCommand.ExecuteAsync(null);

        Assert.True(Assert.Single(host.SyncService.Pushes).TagsOnly);
    }

    [Fact]
    public void PushAllTags_NeedsARemote_AndSaysSo()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("main", null, 0, 0) with { Remotes = [] });

        Assert.False(Sync.CanPushTags);
        Assert.False(Sync.CanOpenPushMenu);
        Assert.Contains("no remote", Sync.BuildPushMenu()[^1].DisabledReason);
    }

    [Fact]
    public async Task ABranchWhoseUpstreamHasAnotherName_PushesToThatName_SoTheUpstreamMoves()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("fix", "origin/release-1", 1, 0));

        await Sync.PushCommand.ExecuteAsync(null);

        var request = Assert.Single(host.SyncService.Pushes);
        Assert.Equal("fix", request.Branch);
        Assert.Equal("release-1", request.Destination);
        Assert.Contains("origin/release-1", Sync.PushButtonToolTip);
        Assert.Contains("fix to release-1", Assert.Single(host.Toasts.Toasts).Text);
    }

    [Fact]
    public async Task ABranchWithTheSameNameUpstream_SendsNoDestination()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("topic", "origin/topic", 1, 0));

        await Sync.PushCommand.ExecuteAsync(null);

        Assert.Null(Assert.Single(host.SyncService.Pushes).Destination);
    }

    [Fact]
    public async Task AForcePushOfAFeatureBranchOntoAProtectedUpstream_AsksAboutTheProtectedBranch()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("fix", "origin/main", 1, 0));

        await Sync.ForcePushCommand.ExecuteAsync(null);

        Assert.Contains("main", Assert.Single(host.Dialogs.Confirms).Message);
        Assert.Contains("main", Assert.Single(host.Dialogs.Dangers).Title);
        var request = Assert.Single(host.SyncService.Pushes);
        Assert.True(request.ForceWithLease);
        Assert.Equal("main", request.Destination);
    }

    [Fact]
    public async Task ForcePush_OnAProtectedBranch_AsksTwice_AndAlwaysUsesTheLease()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 1, 0));

        await Sync.ForcePushCommand.ExecuteAsync(null);

        Assert.Single(host.Dialogs.Confirms);
        Assert.Contains("protected", host.Dialogs.Confirms[0].Message);
        var danger = Assert.Single(host.Dialogs.Dangers);
        Assert.Contains("Git still refuses", danger.Consequence);
        Assert.Equal([new SyncPushRequest("origin", "main", false, true, false)], host.SyncService.Pushes);
    }

    [Fact]
    public async Task ForcePush_OnAnOrdinaryBranch_AsksOnlyTheDangerQuestion()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("topic", "origin/topic", 1, 0));

        await Sync.ForcePushCommand.ExecuteAsync(null);

        Assert.Empty(host.Dialogs.Confirms);
        Assert.Single(host.Dialogs.Dangers);
        Assert.True(host.SyncService.Pushes[0].ForceWithLease);
    }

    [Fact]
    public async Task ForcePush_IsNotSent_WhenTheUserDeclines()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("topic", "origin/topic", 1, 0));
        host.Dialogs.DangerResult = false;

        await Sync.ForcePushCommand.ExecuteAsync(null);

        Assert.Empty(host.SyncService.Pushes);
    }

    [Fact]
    public async Task ForcePush_SkipsTheDangerQuestion_WhenTheToggleIsOff_ButNeverTheProtectedBranchQuestion()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 1, 0));
        host.Settings.Store.Update<SafetySettings>(current => current with { ConfirmForcePush = false });

        await Sync.ForcePushCommand.ExecuteAsync(null);

        Assert.Single(host.Dialogs.Confirms);
        Assert.Empty(host.Dialogs.Dangers);
    }

    [Fact]
    public async Task AFailedPush_ShowsTheGitError_AndNoSuccessToast()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("topic", "origin/topic", 1, 0));
        host.SyncService.FailWith = new cGitDiff.Core.Git.GitError(["push"], 1, "error: failed to push some refs");

        await Sync.PushCommand.ExecuteAsync(null);

        var error = Assert.Single(host.Dialogs.Errors);
        Assert.Contains("Push failed", error.Title);
        Assert.Empty(host.Toasts.Toasts);
    }

    [Fact]
    public void ThePullMenu_OffersThreeModes_WithTheDefaultChecked_AndFetchOnly()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));
        host.Settings.Store.Update<SettingsGit>(current => current with { PullDefault = SyncPullMode.Merge });

        var menu = Sync.BuildPullMenu();

        Assert.Equal(["Pull (fast-forward only)", "Pull and merge", "Pull and rebase", string.Empty, "Fetch only"], menu.Select(item => item.Header));
        Assert.Equal([false, true, false], menu.Take(3).Select(item => item.IsChecked));
        Assert.All(menu.Take(3), item => Assert.Equal("PullMode", item.RadioGroup));
    }

    [Fact]
    public void ThePushMenu_NamesTheTarget_AndMarksTheForcePushAsDanger()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("feature", null, 0, 0));

        var menu = Sync.BuildPushMenu();

        Assert.Equal("Publish to origin/feature", menu[0].Header);
        Assert.True(menu[1].IsDanger);
        Assert.Contains("lease", menu[1].Header);
        Assert.Equal("Push all tags", menu[^1].Header);
    }
}
