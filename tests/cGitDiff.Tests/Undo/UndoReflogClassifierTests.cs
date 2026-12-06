using cGitDiff.Core.Undo;

namespace cGitDiff.Tests.Undo;

public sealed class UndoReflogClassifierTests
{
    [Theory]
    [InlineData("commit: Add blame view", UndoKind.Commit, "--soft")]
    [InlineData("commit (amend): Add blame view", UndoKind.Amend, "--soft")]
    [InlineData("commit (merge): Merge branch 'side'", UndoKind.Merge, "--keep")]
    [InlineData("cherry-pick: Add blame view", UndoKind.Commit, "--keep")]
    [InlineData("revert: Revert \"Add blame view\"", UndoKind.Commit, "--keep")]
    [InlineData("merge side: Fast-forward", UndoKind.Merge, "--keep")]
    [InlineData("merge side: Merge made by the 'ort' strategy.", UndoKind.Merge, "--keep")]
    [InlineData("pull: Fast-forward", UndoKind.Merge, "--keep")]
    [InlineData("pull origin main: Merge made by the 'ort' strategy.", UndoKind.Merge, "--keep")]
    [InlineData("rebase (finish): returning to refs/heads/side", UndoKind.Rebase, "--keep")]
    [InlineData("pull --rebase (finish): returning to refs/heads/main", UndoKind.Rebase, "--keep")]
    public void Recognized_subjects_map_to_their_kind_and_reset_flavor(string subject, UndoKind kind, string resetSwitch)
    {
        UndoClassification? result = UndoReflogClassifier.Classify(subject);

        Assert.Equal(kind, result?.Kind);
        Assert.Equal(resetSwitch, result?.ResetSwitch);
    }

    [Fact]
    public void A_reset_subject_leaves_the_flavor_to_the_working_tree()
    {
        UndoClassification? result = UndoReflogClassifier.Classify("reset: moving to HEAD~1");

        Assert.Equal(UndoKind.Reset, result?.Kind);
        Assert.Null(result?.ResetSwitch);
    }

    [Theory]
    [InlineData("commit (initial): first")]
    [InlineData("checkout: moving from main to feature")]
    [InlineData("rebase (pick): Add blame view")]
    [InlineData("rebase (start): checkout main")]
    [InlineData("rebase (abort): returning to refs/heads/side")]
    [InlineData("pull --rebase (start): checkout abc1234")]
    [InlineData("pull --rebase (abort): returning to refs/heads/main")]
    [InlineData("am: Add blame view")]
    [InlineData("branch: Created from HEAD")]
    [InlineData("")]
    public void Anything_else_is_not_undoable(string subject)
    {
        Assert.Null(UndoReflogClassifier.Classify(subject));
    }
}
