using cGitDiff.Picker;
using cGitDiff.Dialogs;
using cGitDiff.Core.Worktree;
using cGitDiff.Toasts;
using cGitDiff.Worktree;

namespace cGitDiff.Tests.Pickers;

public sealed class WorktreeActionsTests : IDisposable
{
    private readonly WorktreeRepoFixture fixture = new();

    public WorktreeActionsTests()
    {
        fixture.FocusMain();
        TestAsync.Run(Kit.Monitor.RefreshAsync(true, CancellationToken.None));
    }

    private PickerTestKit Kit => fixture.Kit;

    private WorktreeActions Actions => Kit.WorktreeActions;

    public void Dispose()
    {
        fixture.Dispose();
    }

    private cGitDiff.Core.Repo.RepoWorktreeInfo Info(string path)
    {
        return Kit.Monitor.Worktrees.Single(info => string.Equals(Path.GetFullPath(info.Path), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RemovingACleanWorktree_AsksASimpleQuestion_ThenRemovesItFromTheMainWorktree()
    {
        await Actions.RemoveAsync(Info(fixture.LinkedPath));

        Assert.Single(Kit.Dialogs.Confirms);
        Assert.Empty(Kit.Dialogs.Dangers);
        var call = Assert.Single(Kit.Worktrees.Calls);
        Assert.StartsWith($"remove {fixture.LinkedPath} force=False", call, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RemovingADirtyWorktree_ShowsTheFilesInADangerDialog_AndNeedsForce()
    {
        Kit.Status.SetChanges(fixture.LinkedPath, "a.txt", "new/untracked.txt");

        await Actions.RemoveAsync(Info(fixture.LinkedPath));

        var danger = Assert.Single(Kit.Dialogs.Dangers);
        Assert.Equal(["a.txt", "new/untracked.txt"], danger.Items);
        Assert.Contains("--force", danger.ConfirmText, StringComparison.Ordinal);
        Assert.Empty(Kit.Dialogs.Confirms);
        Assert.Contains("force=True", Assert.Single(Kit.Worktrees.Calls), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RemovingACleanWorktree_OffersAnUndo_ThatAddsItBackOnItsBranch()
    {
        var removed = Info(fixture.LinkedPath);

        await Actions.RemoveAsync(removed);

        var offered = Assert.Single(Kit.Toasts.ActionToasts);
        Assert.Equal(ToastKind.Success, offered.Kind);
        Assert.Equal("Undo", offered.Action.Label);
        Assert.Contains("Removed worktree", offered.Text, StringComparison.Ordinal);
        Directory.Delete(fixture.LinkedPath, true);

        offered.Action.Invoke();
        await global::cGitDiff.Tests.Blame.BlameWait.UntilAsync(() => Kit.Worktrees.Calls.Count == 2);

        Assert.Equal($"add {removed.Path} Existing feature  lock=False", Kit.Worktrees.Calls[1]);
        Assert.Contains(Kit.Toasts.Toasts, toast => toast.Kind == ToastKind.Success && toast.Text.StartsWith("Restored worktree", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheUndoOfARemoval_SaysWhyItCannotRestore_WhenTheFolderIsBackOrTheBranchIsTakenOrGone()
    {
        var removed = Info(fixture.LinkedPath);
        await Actions.RemoveAsync(removed);

        await Actions.UndoRemoveAsync(removed);
        Directory.Delete(fixture.LinkedPath, true);
        Kit.Refs.Refs = PickerData.Refs([PickerData.Local("feature", null, 0, 0, fixture.MainPath)], [], "main");
        TestAsync.Run(Kit.RefCache.RefreshAsync(Kit.Workspace.Repo!, CancellationToken.None));
        await Actions.UndoRemoveAsync(removed);
        Kit.Refs.Refs = PickerData.Refs([PickerData.Local("main")], [], "main");
        TestAsync.Run(Kit.RefCache.RefreshAsync(Kit.Workspace.Repo!, CancellationToken.None));
        await Actions.UndoRemoveAsync(removed);

        var reasons = Kit.Toasts.Toasts.Where(toast => toast.Kind == ToastKind.Info).Select(toast => toast.Text).ToList();
        Assert.Equal(3, reasons.Count);
        Assert.Contains("exists again", reasons[0], StringComparison.Ordinal);
        Assert.Contains("is checked out in", reasons[1], StringComparison.Ordinal);
        Assert.Contains("no longer exists", reasons[2], StringComparison.Ordinal);
        Assert.Single(Kit.Worktrees.Calls);
    }

    [Fact]
    public async Task RemovingADirtyWorktreeWithForce_OffersNoUndo_BecauseTheChangesAreGone()
    {
        Kit.Status.SetChanges(fixture.LinkedPath, "a.txt");

        await Actions.RemoveAsync(Info(fixture.LinkedPath));

        Assert.Empty(Kit.Toasts.ActionToasts);
        Assert.Contains(Kit.Toasts.Toasts, toast => toast.Kind == ToastKind.Success && toast.Text.StartsWith("Removed worktree", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DecliningTheRemoval_RemovesNothing()
    {
        Kit.Dialogs.ConfirmResult = false;

        await Actions.RemoveAsync(Info(fixture.LinkedPath));

        Assert.Empty(Kit.Worktrees.Calls);
    }

    [Fact]
    public async Task ALockedWorktree_IsNotRemoved_AndTheUserIsToldToUnlockFirst()
    {
        Kit.WorktreeList.Worktrees[1] = PickerData.Worktree(fixture.LinkedPath, "feature", false, true, true);
        await Kit.Monitor.RefreshAsync(true, CancellationToken.None);

        await Actions.RemoveAsync(Info(fixture.LinkedPath));

        Assert.Empty(Kit.Worktrees.Calls);
        Assert.Empty(Kit.Dialogs.Confirms);
        Assert.Contains(Kit.Toasts.Toasts, toast => toast.Kind == ToastKind.Warning && toast.Text.Contains("Unlock", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheMainWorktree_CannotBeRemoved()
    {
        await Actions.RemoveAsync(Info(fixture.MainPath));

        Assert.Empty(Kit.Worktrees.Calls);
        Assert.Contains(Kit.Toasts.Toasts, toast => toast.Kind == ToastKind.Warning && toast.Text.Contains("main worktree", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RemovingTheFocusedWorktree_MovesTheWindowToTheMainWorktreeFirst()
    {
        fixture.FocusLinked();
        await Kit.Monitor.RefreshAsync(true, CancellationToken.None);

        await Actions.RemoveAsync(Info(fixture.LinkedPath));

        Assert.Equal(Path.GetFileName(fixture.MainPath), Kit.Workspace.Repo!.DisplayName);
        var call = Assert.Single(Kit.Worktrees.Calls);
        Assert.Contains($"from={fixture.MainPath}", call, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Prune_ListsWhatWouldGo_BeforeDoingIt()
    {
        Kit.Worktrees.PruneList.Add(fixture.MissingPath);

        await Actions.PruneAsync();

        var danger = Assert.Single(Kit.Dialogs.Dangers);
        Assert.Equal([fixture.MissingPath], danger.Items);
        Assert.Equal(["prune dryRun=True", "prune dryRun=False"], Kit.Worktrees.Calls);
    }

    [Fact]
    public async Task Prune_WithNothingStale_SaysSo_AndAsksNothing()
    {
        await Actions.PruneAsync();

        Assert.Empty(Kit.Dialogs.Dangers);
        Assert.Equal(["prune dryRun=True"], Kit.Worktrees.Calls);
        Assert.Contains(Kit.Toasts.Toasts, toast => toast.Kind == ToastKind.Info);
    }

    [Fact]
    public async Task Prune_WhenDeclined_OnlyPreviews()
    {
        Kit.Worktrees.PruneList.Add(fixture.MissingPath);
        Kit.Dialogs.DangerResult = false;

        await Actions.PruneAsync();

        Assert.Equal(["prune dryRun=True"], Kit.Worktrees.Calls);
    }

    [Fact]
    public async Task Lock_TakesAnOptionalReason()
    {
        Kit.Dialogs.FillCustom = content => ((WorktreeTextDialogViewModel)content).Text = "  on the SSD ";

        await Actions.LockAsync(Info(fixture.LinkedPath));

        Assert.Equal($"lock {fixture.LinkedPath} on the SSD", Kit.Worktrees.Calls.Single());
    }

    [Fact]
    public async Task Lock_WithNoReason_PassesNull()
    {
        Kit.Dialogs.FillCustom = content => ((WorktreeTextDialogViewModel)content).Text = "   ";

        await Actions.LockAsync(Info(fixture.LinkedPath));

        Assert.Equal($"lock {fixture.LinkedPath} ", Kit.Worktrees.Calls.Single());
    }

    [Fact]
    public async Task Unlock_RunsFromTheMainWorktree()
    {
        await Actions.UnlockAsync(Info(fixture.LinkedPath));

        Assert.Equal($"unlock {fixture.LinkedPath}", Kit.Worktrees.Calls.Single());
    }

    [Fact]
    public async Task Move_AsksForTheNewFolder_AndRefusesARelativeOne()
    {
        var moved = Path.Combine(Path.GetTempPath(), "moved");
        WorktreeTextDialogViewModel? dialog = null;
        Kit.Dialogs.FillCustom = content =>
        {
            dialog = (WorktreeTextDialogViewModel)content;
            Assert.True(dialog.CanConfirm);
            dialog.Text = "relative";
            Assert.False(dialog.CanConfirm);
            Assert.NotNull(dialog.Error);
            dialog.Text = moved;
        };

        await Actions.MoveAsync(Info(fixture.LinkedPath));

        Assert.Equal($"move {fixture.LinkedPath} {moved}", Kit.Worktrees.Calls.Single());
        Assert.Null(dialog!.Error);
    }

    [Fact]
    public async Task TheLockDialog_ReadsLikeTheDemo_WithAnIntroAHintFreeBoxAndAPlaceholder()
    {
        WorktreeTextDialogViewModel? dialog = null;
        Kit.Dialogs.FillCustom = content => dialog = (WorktreeTextDialogViewModel)content;

        await Actions.LockAsync(Info(fixture.LinkedPath));

        var request = Kit.Dialogs.Customs.Single();
        Assert.Equal("Lock worktree", request.Title);
        Assert.Equal("Lock", request.ConfirmText);
        Assert.StartsWith("A locked worktree is never pruned or removed", dialog!.Intro, StringComparison.Ordinal);
        Assert.True(dialog.HasIntro);
        Assert.Equal("Reason", dialog.Label);
        Assert.Equal("On the external SSD", dialog.Placeholder);
        Assert.False(dialog.HasHint);
        Assert.False(dialog.UsesCodeFont);
        Assert.True(dialog.CanConfirm);
    }

    [Fact]
    public async Task TheMoveDialog_ReadsLikeTheDemo_WithTheFolderInTheCodeFontAndTheMoveHint()
    {
        WorktreeTextDialogViewModel? dialog = null;
        Kit.Dialogs.FillCustom = content => dialog = (WorktreeTextDialogViewModel)content;
        Kit.Dialogs.CustomResult = false;

        await Actions.MoveAsync(Info(fixture.LinkedPath));

        Assert.Equal("Move worktree", Kit.Dialogs.Customs.Single().Title);
        Assert.Equal("New folder", dialog!.Label);
        Assert.Equal("Runs git worktree move; open tabs follow the new path.", dialog.Hint);
        Assert.False(dialog.HasIntro);
        Assert.True(dialog.UsesCodeFont);
        Assert.Equal(fixture.LinkedPath, dialog.Text);
        Assert.Empty(Kit.Worktrees.Calls);
    }

    [Fact]
    public async Task Add_FromACommit_ShowsThatCommitReadOnly_WithItsShortIdAndSubject()
    {
        Kit.HistoryLog.Subjects["abcdef0123456789"] = "Fix the crash on open";
        PickerCommitSummary? summary = null;
        Kit.Dialogs.FillCustom = content =>
        {
            var dialog = (WorktreeAddDialogViewModel)content;
            summary = dialog.StartSummary;
            Assert.True(dialog.ShowStartSummary);
            Assert.False(dialog.ShowStartEditor);
            dialog.IsExisting = true;
            Assert.False(dialog.ShowStartSummary);
            Assert.False(dialog.ShowStartEditor);
        };
        Kit.Dialogs.CustomResult = false;

        await Actions.AddFromCommitAsync("abcdef0123456789");

        Assert.Equal(new PickerCommitSummary("abcdef0", "Fix the crash on open", false), summary);
    }

    [Fact]
    public async Task Add_FromTheMenuOrABranch_KeepsTheStartPointEditable()
    {
        var shown = new List<(bool Summary, bool Editor)>();
        Kit.Dialogs.FillCustom = content =>
        {
            var dialog = (WorktreeAddDialogViewModel)content;
            dialog.IsNew = true;
            shown.Add((dialog.ShowStartSummary, dialog.ShowStartEditor));
        };
        Kit.Dialogs.CustomResult = false;

        await Actions.AddAsync();
        await Actions.AddFromBranchAsync("feature");

        Assert.Equal([(false, true), (false, true)], shown);
        Assert.Empty(Kit.HistoryLog.Reads);
    }

    [Fact]
    public async Task Add_FromACommitThatCannotBeRead_OpensNoDialog()
    {
        await Actions.AddFromCommitAsync("0000000000000000");

        Assert.Empty(Kit.Dialogs.Customs);
        Assert.Empty(Kit.Worktrees.Calls);
        Assert.Contains(Kit.Toasts.Toasts, toast => toast.Kind == ToastKind.Error);
    }

    [Fact]
    public async Task Add_FromTheDialog_CreatesTheWorktree_AndSwitchesTheWindowToIt()
    {
        var folder = Path.Combine(Path.GetTempPath(), "cgitdiff-new-worktree-" + Guid.NewGuid().ToString("N"));
        Kit.Dialogs.FillCustom = content =>
        {
            var dialog = (WorktreeAddDialogViewModel)content;
            dialog.IsNew = true;
            dialog.NewBranchName = "feature/new";
            dialog.Folder = folder;
        };

        TestAsync.Run(Kit.RefCache.RefreshAsync(Kit.Workspace.Repo!, CancellationToken.None));

        await Actions.AddAsync();

        Assert.Equal([$"add {folder} New feature/new HEAD lock=False"], Kit.Worktrees.Calls);
        Assert.Equal([folder], Kit.Windows.Focused);
    }

    [Fact]
    public async Task Add_FromACommit_OpensOnANewBranchAtThatCommit_AndCanStayInThisWindow()
    {
        Kit.HistoryLog.Subjects["abc1234"] = "A commit subject";
        var folder = Path.Combine(Path.GetTempPath(), "cgitdiff-new-worktree-" + Guid.NewGuid().ToString("N"));
        Kit.Dialogs.FillCustom = content =>
        {
            var dialog = (WorktreeAddDialogViewModel)content;
            Assert.Equal(WorktreeBranchMode.New, dialog.Mode);
            Assert.Equal("abc1234", dialog.StartPoint);
            dialog.NewBranchName = "from-commit";
            dialog.Folder = folder;
            dialog.SwitchToIt = false;
        };

        await Actions.AddFromCommitAsync("abc1234");

        Assert.Contains("New from-commit abc1234", Kit.Worktrees.Calls.Single(), StringComparison.Ordinal);
        Assert.Empty(Kit.Windows.Focused);
    }

    [Fact]
    public async Task Add_FromABranch_PreselectsThatBranch()
    {
        string? chosen = null;
        Kit.Refs.Refs = PickerData.Refs([PickerData.Local("main", null, 0, 0, fixture.MainPath), PickerData.Local("hotfix")], [], "main");
        TestAsync.Run(Kit.RefCache.RefreshAsync(Kit.Workspace.Repo!, CancellationToken.None));
        Kit.Dialogs.FillCustom = content => chosen = ((WorktreeAddDialogViewModel)content).SelectedBranch;
        Kit.Dialogs.CustomResult = false;

        await Actions.AddFromBranchAsync("hotfix");

        Assert.Equal("hotfix", chosen);
        Assert.Empty(Kit.Worktrees.Calls);
    }

    [Fact]
    public async Task OpenInANewWindow_GoesThroughTheWindowService()
    {
        await Actions.OpenInNewWindowAsync(fixture.LinkedPath);

        Assert.Equal([fixture.LinkedPath], Kit.Windows.Opened);
    }

    [Fact]
    public async Task WithoutARepository_NothingRuns()
    {
        Kit.Workspace.Close();

        await Actions.AddAsync();
        await Actions.PruneAsync();
        await Actions.RepairAsync();

        Assert.Empty(Kit.Worktrees.Calls);
        Assert.False(Actions.HasRepository);
    }
}
