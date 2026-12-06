using System.Windows.Input;
using cGitDiff.Conflict;
using cGitDiff.Core.Rebase;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Operations;
using cGitDiff.Palette;
using cGitDiff.Rebase;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Ops;
using cGitDiff.Tests.Rebase;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.Shell;

public sealed class ShellRepoStateBarSourceTests : IDisposable
{
    private readonly ShellTestHost host = new();
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly RebaseTestEditor editor = new();
    private readonly FakeMergeService merge = new();
    private readonly FakeNavigator navigator = new();
    private readonly CountingCommand newBranch = new();
    private readonly ServiceProvider services;
    private readonly cGitDiff.Tests.Pickers.FakeWorktreeService worktrees = new();
    private readonly ShellRepoStateBarSource source;

    public ShellRepoStateBarSourceTests()
    {
        var registry = new PaletteCommandRegistry([new FakePaletteSource(new PaletteCommand(ShellRepoStateBarSource.NewBranchCommandId, "New branch", "Branch", newBranch, false))]);
        services = new ServiceCollection().AddSingleton(registry).BuildServiceProvider();
        var runner = new OperationRunner(host.Workspace, host.Dialogs, host.Toasts, new FakeAutostash(), new FakeUiDispatcher());
        source = new ShellRepoStateBarSource(host.Monitor, merge, ContinuationOver(merge), navigator, runner, host.Dialogs, host.Toasts, services, new FakeUiDispatcher(), host.Sync, worktrees);
        host.Workspace.Focus(ShellSnapshots.Repo);
    }

    private RebaseContinuation ContinuationOver(FakeMergeService mergeService)
    {
        var todos = new RebaseTodoService();
        var rebases = new RebaseInteractiveService(ops.Context.Clients, ops.Runner, todos, editor.Options);
        return new RebaseContinuation(rebases, mergeService, todos, host.Dialogs, new FakeUiDispatcher());
    }

    public void Dispose()
    {
        editor.Dispose();
        source.Dispose();
        services.Dispose();
        host.Dispose();
    }

    [Fact]
    public void WithoutARepository_ThereIsNoBar()
    {
        Assert.Empty(source.Build(ShellRepoSnapshot.Empty));
    }

    [Fact]
    public void ACleanBranch_HasNoBar()
    {
        Assert.Empty(source.Build(ShellSnapshots.OnBranch("main", "origin/main", 0, 0)));
    }

    [Theory]
    [InlineData(RepoStateKind.Rebase, SymbolRegular.ArrowRepeatAll24)]
    [InlineData(RepoStateKind.Merge, SymbolRegular.BranchFork24)]
    [InlineData(RepoStateKind.CherryPick, SymbolRegular.Branch24)]
    [InlineData(RepoStateKind.Revert, SymbolRegular.ArrowUndo24)]
    public void EachOperationBarWearsItsOwnGlyph(RepoStateKind kind, SymbolRegular glyph)
    {
        var entry = Assert.Single(source.Build(ShellSnapshots.InProgress(kind, 1, 2)));

        Assert.Equal(glyph, entry.Icon);
    }

    [Fact]
    public void TheLockedAndLooseConflictBarsWearTheirOwnGlyphs_AndTheDetachedOneKeepsTheSeverityGlyph()
    {
        var locked = Assert.Single(source.Build(ShellSnapshots.OnBranch("main", "origin/main", 0, 0) with { IsLocked = true }));
        var conflicts = Assert.Single(source.Build(ShellSnapshots.OnBranch("main", "origin/main", 0, 0) with { ConflictPaths = ["a.txt"] }));
        var detached = Assert.Single(source.Build(ShellSnapshots.Detached()));

        Assert.Equal(SymbolRegular.LockClosed24, locked.Icon);
        Assert.Equal(SymbolRegular.Merge24, conflicts.Icon);
        Assert.Null(detached.Icon);
        Assert.Equal(SymbolRegular.Info24, detached.DisplayIcon);
    }

    [Fact]
    public void ALockedWorktree_HasABarWithItsReason_AndAnUnlockButton()
    {
        var entry = Assert.Single(source.Build(ShellSnapshots.OnBranch("main", "origin/main", 0, 0) with { IsLocked = true, LockReason = "on a USB stick" }));

        Assert.Equal("state.locked", entry.Id);
        Assert.Equal("This worktree is locked — on a USB stick. Git will not prune or remove it.", entry.Text);
        Assert.Equal("Unlock", Assert.Single(entry.Actions).Label);
    }

    [Fact]
    public void ALockWithoutAReason_DropsTheDash()
    {
        var entry = Assert.Single(source.Build(ShellSnapshots.OnBranch("main", "origin/main", 0, 0) with { IsLocked = true }));

        Assert.Equal("This worktree is locked. Git will not prune or remove it.", entry.Text);
    }

    [Fact]
    public async Task Unlock_RunsGitWorktreeUnlockOnThisWorktree_AndSaysSo()
    {
        var snapshot = ShellSnapshots.OnBranch("main", "origin/main", 0, 0) with { IsLocked = true };
        var entry = Assert.Single(source.Build(snapshot));

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)Assert.Single(entry.Actions).Command).ExecuteAsync(null);

        Assert.Equal([$"unlock {snapshot.Repo!.WorktreeRoot}"], worktrees.Calls);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Text == "Worktree unlocked.");
    }

    [Fact]
    public void ADetachedLockedWorktree_ShowsOnlyTheDetachedBar()
    {
        var entry = Assert.Single(source.Build(ShellSnapshots.Detached() with { IsLocked = true }));

        Assert.Equal("state.detached", entry.Id);
    }

    [Fact]
    public void EveryBar_LeadsWithABoldPhrase_AndTheRestIsPlain()
    {
        var rebase = Assert.Single(source.Build(ShellSnapshots.InProgress(RepoStateKind.Rebase, 2, 5)));
        var detached = Assert.Single(source.Build(ShellSnapshots.Detached()));
        var locked = Assert.Single(source.Build(ShellSnapshots.OnBranch("main", "origin/main", 0, 0) with { IsLocked = true, LockReason = "on a USB stick" }));
        var diverged = Assert.Single(source.Build(ShellSnapshots.OnBranch("main", "origin/main", 2, 3)));

        Assert.Equal("Rebase in progress", Assert.Single(rebase.Rich.Runs, run => run.IsBold).Text);
        Assert.Equal("Detached HEAD", Assert.Single(detached.Rich.Runs, run => run.IsBold).Text);
        Assert.Equal("0123456", Assert.Single(detached.Rich.Runs, run => run.IsMono).Text);
        Assert.Equal("This worktree is locked", Assert.Single(locked.Rich.Runs, run => run.IsBold).Text);
        Assert.Equal("Your branch and origin/main have diverged", Assert.Single(diverged.Rich.Runs, run => run.IsBold).Text);
    }

    [Fact]
    public void Resolve_IsTheAccentButtonWithAnIcon_AndCountsTheConflicts()
    {
        var entry = Assert.Single(source.Build(ShellSnapshots.InProgress(RepoStateKind.Merge, 1, 1, "a.txt", "b.txt", "c.txt")));

        var resolve = entry.Actions[0];
        Assert.Equal("Resolve 3 conflicts", resolve.Label);
        Assert.Equal(ShellStateBarActionAppearance.Accent, resolve.Appearance);
        Assert.True(resolve.HasIcon);
        Assert.All(entry.Actions.Skip(1), action => Assert.Equal(ShellStateBarActionAppearance.Default, action.Appearance));
    }

    [Fact]
    public void AMerge_HasNoSkip_ButRebaseCherryPickAndRevertDo()
    {
        Assert.DoesNotContain(Assert.Single(source.Build(ShellSnapshots.InProgress(RepoStateKind.Merge, 1, 1))).Actions, action => action.Label.StartsWith("Skip", StringComparison.Ordinal));
        Assert.All(
            new[] { RepoStateKind.Rebase, RepoStateKind.CherryPick, RepoStateKind.Revert },
            kind => Assert.Contains(Assert.Single(source.Build(ShellSnapshots.InProgress(kind, 1, 2))).Actions, action => action.Label.StartsWith("Skip", StringComparison.Ordinal)));
    }

    [Fact]
    public void ARebaseWithConflicts_SaysWhereItIs_AndCannotContinueYet()
    {
        var entry = Assert.Single(source.Build(ShellSnapshots.InProgress(RepoStateKind.Rebase, 2, 5, "a.txt", "b.txt")));

        Assert.Equal(ShellStateBarSeverity.Warning, entry.Severity);
        Assert.Contains("Rebase in progress", entry.Text);
        Assert.Contains("feature", entry.Text);
        Assert.Contains("2 of 5", entry.Text);
        Assert.Contains("2 files in conflict", entry.Text);
        Assert.Equal(["Resolve 2 conflicts", "Continue", "Skip commit", "Abort"], entry.Actions.Select(action => action.Label));
        var proceed = entry.Actions[1];
        Assert.False(proceed.Command.CanExecute(null));
        Assert.Equal("Resolve the conflicts first", proceed.ToolTip);
    }

    [Fact]
    public async Task ARebaseWithoutConflicts_CanContinue_AndTheRunnerRefreshesTheWindow()
    {
        var entry = Assert.Single(source.Build(ShellSnapshots.InProgress(RepoStateKind.Rebase, 2, 5)));
        Assert.Equal(["Continue", "Skip commit", "Abort"], entry.Actions.Select(action => action.Label));
        await Run(entry.Actions[0].Command);

        Assert.Equal(["continue Rebase"], merge.Calls);
        Assert.Contains(RepoChangeFlags.All, host.Workspace.Refreshes);
    }

    [Fact]
    public void AMerge_CommitsInsteadOfContinuing_HasNoSkip_AndSaysWhenAllIsResolved()
    {
        var entry = Assert.Single(source.Build(ShellSnapshots.InProgress(RepoStateKind.Merge, 0, 0)));

        Assert.Equal(["Commit merge", "Abort merge"], entry.Actions.Select(action => action.Label));
        Assert.Contains("All conflicts resolved", entry.Text);
    }

    [Theory]
    [InlineData(RepoStateKind.CherryPick, "Cherry-pick in progress")]
    [InlineData(RepoStateKind.Revert, "Revert in progress")]
    [InlineData(RepoStateKind.Am, "Applying a patch series")]
    public void CherryPickRevertAndAm_CanSkip(RepoStateKind kind, string text)
    {
        var entry = Assert.Single(source.Build(ShellSnapshots.InProgress(kind, 1, 2)));

        Assert.Contains(text, entry.Text);
        Assert.Contains("Skip", entry.Actions.Select(action => action.Label));
    }

    [Fact]
    public async Task Resolve_OpensTheConflictPage()
    {
        var entry = Assert.Single(source.Build(ShellSnapshots.InProgress(RepoStateKind.Merge, 0, 0, "a.txt")));

        await Run(entry.Actions[0].Command);

        var visit = Assert.Single(navigator.Visits);
        Assert.Equal(WorkspacePageKeys.Conflict, visit.Key);
        Assert.IsType<ConflictPageRequest>(visit.Parameter);
    }

    [Fact]
    public async Task Abort_AsksFirst_AndOnlyRunsWhenConfirmed()
    {
        var entry = Assert.Single(source.Build(ShellSnapshots.InProgress(RepoStateKind.Merge, 0, 0)));
        var abort = entry.Actions[^1].Command;
        host.Dialogs.DangerResult = false;

        await Run(abort);
        Assert.Empty(merge.Calls);

        host.Dialogs.DangerResult = true;
        await Run(abort);

        Assert.Equal(["abort Merge"], merge.Calls);
        Assert.Equal(2, host.Dialogs.Dangers.Count);
        Assert.Contains("merge", host.Dialogs.Dangers[0].Title);
    }

    [Fact]
    public void ConflictsWithoutAnOperation_ShowAResolveBar()
    {
        var snapshot = ShellSnapshots.OnBranch("main", "origin/main", 0, 0) with { ConflictPaths = ["a.txt"] };

        var entry = Assert.Single(source.Build(snapshot));

        Assert.Contains("1 file in conflict", entry.Text);
        Assert.Equal(["Resolve 1 conflict"], entry.Actions.Select(action => action.Label));
    }

    [Fact]
    public void ADetachedHeadWhileBisecting_HasNoBar_BecauseBisectDetachesOnPurpose()
    {
        var detached = ShellSnapshots.Detached();
        var bisecting = detached with { State = detached.State with { IsBisecting = true } };

        Assert.Empty(source.Build(bisecting));
    }

    [Fact]
    public void ADetachedHead_OffersToCreateABranch_ThroughThePaletteCommand()
    {
        var entry = Assert.Single(source.Build(ShellSnapshots.Detached()));
        var create = entry.Actions[0].Command;

        Assert.Contains("Detached HEAD at 0123456", entry.Text);
        Assert.Equal(ShellStateBarSeverity.Informational, entry.Severity);
        Assert.True(create.CanExecute(null));
        create.Execute(null);
        Assert.Equal(1, newBranch.Executions);
    }

    [Fact]
    public void ADivergedBranch_OffersToRebaseOrMerge()
    {
        var entry = Assert.Single(source.Build(ShellSnapshots.OnBranch("main", "origin/main", 2, 3)));

        Assert.Contains("2 ahead, 3 behind", entry.Text);
        Assert.Equal(["Pull and rebase", "Pull and merge"], entry.Actions.Select(action => action.Label));
    }

    [Fact]
    public async Task TheDivergedBarsButtons_RunThePullWithThatMode()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 2, 3));
        var entry = Assert.Single(source.Build(ShellSnapshots.OnBranch("main", "origin/main", 2, 3)));

        entry.Actions[0].Command.Execute(null);
        await Task.Yield();

        Assert.Equal([SyncPullMode.Rebase], host.SyncService.Pulls.Select(pull => pull.Mode));
    }

    [Fact]
    public void WhenTheSnapshotChanges_TheEntriesFollow_AndChangedIsRaised()
    {
        var raised = 0;
        source.Changed += (_, _) => raised++;

        host.Monitor.Set(ShellSnapshots.InProgress(RepoStateKind.Merge, 0, 0));

        Assert.Equal(1, raised);
        Assert.Single(source.Entries);

        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));

        Assert.Empty(source.Entries);
    }

    /// <summary>The bar's commands are async relay commands; this runs one to the end so the test can assert afterwards.</summary>
    private static Task Run(ICommand command)
    {
        if (command is CommunityToolkit.Mvvm.Input.IAsyncRelayCommand async)
        {
            return async.ExecuteAsync(null);
        }

        command.Execute(null);
        return Task.CompletedTask;
    }
}
