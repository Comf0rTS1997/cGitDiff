using cGitDiff.Core.Worktree;
using cGitDiff.Worktree;

namespace cGitDiff.Tests.Pickers;

public sealed class WorktreeDecisionTests
{
    private static readonly string[] Dirty = ["a.txt", "b/c.txt"];

    [Fact]
    public void TheMainWorktree_IsNeverRemoved_NoMatterWhatElseIsTrue()
    {
        var plan = WorktreeRemovePlanner.Plan(PickerData.Worktree("C:/r", "main", true, true, true), Dirty);

        Assert.Equal(WorktreeRemoveStep.RefuseMain, plan.Step);
        Assert.Empty(plan.DirtyFiles);
    }

    [Fact]
    public void ALockedWorktree_MustBeUnlockedFirst_EvenWhenDirty()
    {
        var plan = WorktreeRemovePlanner.Plan(PickerData.Worktree("C:/r-wt", "f", false, true, true), Dirty);

        Assert.Equal(WorktreeRemoveStep.UnlockFirst, plan.Step);
    }

    [Fact]
    public void ADirtyWorktree_NeedsTheDangerStep_WithItsFileList()
    {
        var plan = WorktreeRemovePlanner.Plan(PickerData.Worktree("C:/r-wt", "f", false), Dirty);

        Assert.Equal(WorktreeRemoveStep.ConfirmDirty, plan.Step);
        Assert.Equal(Dirty, plan.DirtyFiles);
    }

    [Fact]
    public void ACleanWorktree_NeedsOnlyASimpleConfirm()
    {
        var plan = WorktreeRemovePlanner.Plan(PickerData.Worktree("C:/r-wt", "f", false), []);

        Assert.Equal(WorktreeRemoveStep.ConfirmClean, plan.Step);
    }

    [Fact]
    public void TheAddDialog_DefaultsTheFolderToASiblingNamedAfterTheRepoAndBranch()
    {
        var dialog = Dialog(WorktreeBranchMode.Existing, "feature/blame-view");

        Assert.Equal(Path.Combine(ParentFolder, "repo-blame-view"), dialog.Folder);
    }

    [Fact]
    public void TheAddDialog_FollowsTheBranchChoice_UntilTheUserTypesAFolder()
    {
        var dialog = Dialog(WorktreeBranchMode.Existing, "feature/a");

        dialog.SelectedBranch = "hotfix";
        Assert.EndsWith("repo-hotfix", dialog.Folder, StringComparison.Ordinal);

        dialog.Folder = Path.Combine(ParentFolder, "mine");
        dialog.SelectedBranch = "feature/a";
        Assert.EndsWith("mine", dialog.Folder, StringComparison.Ordinal);
    }

    [Fact]
    public void TheAddDialog_FallsBackToANewBranch_WhenEveryBranchIsTaken()
    {
        var dialog = new WorktreeAddDialogViewModel([], ["main"], "repo", ParentFolder, WorktreeBranchMode.Existing, null, "HEAD");

        Assert.Equal(WorktreeBranchMode.New, dialog.Mode);
        Assert.False(dialog.CanUseExisting);
    }

    [Fact]
    public void TheAddDialog_ValidatesPerMode()
    {
        var dialog = Dialog(WorktreeBranchMode.New, null);

        Assert.False(dialog.CanConfirm);
        Assert.Null(dialog.Error);

        dialog.NewBranchName = "bad name";
        Assert.False(dialog.CanConfirm);
        Assert.NotNull(dialog.Error);

        dialog.NewBranchName = "main";
        Assert.Contains("already exists", dialog.Error, StringComparison.Ordinal);

        dialog.NewBranchName = "feature/new";
        Assert.True(dialog.CanConfirm);

        dialog.StartPoint = " ";
        Assert.False(dialog.CanConfirm);

        dialog.IsDetached = true;
        dialog.StartPoint = "abc123";
        Assert.True(dialog.CanConfirm);
    }

    [Fact]
    public void TheAddDialog_RefusesARelativeFolder_AndANonEmptyOne()
    {
        var dialog = Dialog(WorktreeBranchMode.Existing, "hotfix");

        dialog.Folder = "relative/folder";
        Assert.False(dialog.CanConfirm);

        using var folder = new TempFolder();
        File.WriteAllText(Path.Combine(folder.Path, "x.txt"), "x");
        dialog.Folder = folder.Path;
        Assert.False(dialog.CanConfirm);
        Assert.Contains("not empty", dialog.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void TheAddDialog_BuildsTheRightRequestForEachMode()
    {
        var dialog = Dialog(WorktreeBranchMode.Existing, "hotfix");
        dialog.LockWorktree = true;
        dialog.LockReason = "  on a drive ";

        var existing = dialog.ToRequest();
        Assert.Equal((WorktreeBranchMode.Existing, "hotfix", null, true, "on a drive"), (existing.BranchMode, existing.Branch, existing.StartPoint, existing.Lock, existing.LockReason));

        dialog.IsNew = true;
        dialog.NewBranchName = "feature/new";
        dialog.StartPoint = "abc123";
        var created = dialog.ToRequest();
        Assert.Equal((WorktreeBranchMode.New, "feature/new", "abc123"), (created.BranchMode, created.Branch, created.StartPoint));

        dialog.IsDetached = true;
        var detached = dialog.ToRequest();
        Assert.Equal((WorktreeBranchMode.Detached, (string?)null, "abc123"), (detached.BranchMode, detached.Branch, detached.StartPoint));
    }

    [Fact]
    public void TheAddDialog_SwitchesTheWindowByDefault()
    {
        Assert.True(Dialog(WorktreeBranchMode.Existing, "hotfix").SwitchToIt);
    }

    private static string ParentFolder => Path.Combine(Path.GetTempPath(), "work");

    private static WorktreeAddDialogViewModel Dialog(WorktreeBranchMode mode, string? branch)
    {
        return new WorktreeAddDialogViewModel(["feature/a", "feature/blame-view", "hotfix"], ["main", "feature/a", "feature/blame-view", "hotfix"], "repo", ParentFolder, mode, branch, "HEAD");
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = TempDirectory.Create("wt-dialog");
        }

        public string Path { get; }

        public void Dispose()
        {
            TempDirectory.Delete(Path);
        }
    }
}
