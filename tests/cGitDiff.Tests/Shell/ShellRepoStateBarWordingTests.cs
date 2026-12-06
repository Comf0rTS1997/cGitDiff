using cGitDiff.Core.Repo;
using cGitDiff.RichText;
using cGitDiff.Shell;

namespace cGitDiff.Tests.Shell;

/// <summary>The words of the merge, rebase, cherry-pick and revert bars from what git holds, with every missing piece left out.</summary>
public sealed class ShellRepoStateBarWordingTests
{
    private static readonly GitObjectId OntoId = GitObjectId.Parse("1111111111111111111111111111111111111111");
    private static readonly GitObjectId StoppedId = GitObjectId.Parse("2222222222222222222222222222222222222222");

    private static RepoOperationCommit Onto => new(OntoId, "1111111", "main edit");

    private static RepoOperationCommit Stopped => new(StoppedId, "2222222", "side edit");

    private static RichTextLine Words(RepoStateKind kind, RepoOperationDetails details, params string[] conflicts)
    {
        return ShellRepoStateBarTexts.InProgress(ShellSnapshots.InProgress(kind, 2, 5, conflicts) with { Operation = details });
    }

    [Fact]
    public void ARebase_NamesTheBranchTheOntoCommitAndTheStoppedCommit_WithTheIdsInMono()
    {
        var text = Words(RepoStateKind.Rebase, new RepoOperationDetails("feature", Onto, Stopped, null, null), "a.txt", "b.txt");

        Assert.Equal("Rebase in progress — feature onto 1111111: applying 2 of 5 (2222222 side edit). 2 files in conflict.", text.ToPlain());
        Assert.Equal("Rebase in progress", Assert.Single(text.Runs, run => run.IsBold).Text);
        Assert.Equal(["1111111", "2222222"], text.Runs.Where(run => run.IsMono).Select(run => run.Text));
    }

    [Fact]
    public void ARebaseWithoutTheOntoOrStoppedCommit_LeavesThemOut()
    {
        var text = Words(RepoStateKind.Rebase, new RepoOperationDetails("feature", null, null, null, null));

        Assert.Equal("Rebase in progress — feature: applying 2 of 5.", text.ToPlain());
    }

    [Fact]
    public void ARebaseOfADetachedHead_HasNoBranchName()
    {
        var text = ShellRepoStateBarTexts.InProgress(ShellSnapshots.InProgress(RepoStateKind.Rebase, 1, 3) with
        {
            State = ShellSnapshots.State(RepoStateKind.Rebase, 1, 3) with { RebaseHeadName = null },
            Operation = new RepoOperationDetails(null, Onto, null, null, null),
        });

        Assert.Equal("Rebase in progress — onto 1111111: applying 1 of 3.", text.ToPlain());
    }

    [Theory]
    [InlineData(RepoStateKind.CherryPick, "Cherry-pick in progress")]
    [InlineData(RepoStateKind.Revert, "Revert in progress")]
    public void ACherryPickOrRevert_NamesTheStoppedCommit(RepoStateKind kind, string lead)
    {
        var text = Words(kind, new RepoOperationDetails(null, null, Stopped, null, null), "a.txt");

        Assert.Equal($"{lead} — 2222222 side edit. 1 file in conflict.", text.ToPlain());
        Assert.Equal("2222222", Assert.Single(text.Runs, run => run.IsMono).Text);
    }

    [Theory]
    [InlineData(RepoStateKind.CherryPick, "Cherry-pick in progress.")]
    [InlineData(RepoStateKind.Revert, "Revert in progress.")]
    public void ACherryPickOrRevertWithoutTheCommit_SaysOnlyThat(RepoStateKind kind, string expected)
    {
        Assert.Equal(expected, Words(kind, RepoOperationDetails.None).ToPlain());
    }

    [Fact]
    public void AMerge_NamesTheMergedHeadAndTheBranchItGoesInto_AndSaysWhenAllIsResolved()
    {
        var details = new RepoOperationDetails(null, null, null, "side", new RepoOperationCommit(StoppedId, "2222222", "side edit"));

        Assert.Equal("Merge in progress — side into main. All conflicts resolved.", Words(RepoStateKind.Merge, details).ToPlain());
        Assert.Equal("Merge in progress — side into main. 2 files in conflict.", Words(RepoStateKind.Merge, details, "a.txt", "b.txt").ToPlain());
    }

    [Fact]
    public void AMergeWithoutAName_FallsBackToTheCommit_AndWithoutEitherLeavesTheLeadAlone()
    {
        var onlyCommit = new RepoOperationDetails(null, null, null, null, new RepoOperationCommit(StoppedId, "2222222", "side edit"));

        var text = Words(RepoStateKind.Merge, onlyCommit);

        Assert.Equal("Merge in progress — 2222222 into main. All conflicts resolved.", text.ToPlain());
        Assert.Equal("2222222", Assert.Single(text.Runs, run => run.IsMono).Text);
        Assert.Equal("Merge in progress. All conflicts resolved.", Words(RepoStateKind.Merge, RepoOperationDetails.None).ToPlain());
    }

    [Theory]
    [InlineData(RepoStateKind.Rebase)]
    [InlineData(RepoStateKind.Merge)]
    [InlineData(RepoStateKind.CherryPick)]
    [InlineData(RepoStateKind.Revert)]
    [InlineData(RepoStateKind.Am)]
    public void NoBarEverPrintsAMissingPiece_WhateverGitHolds(RepoStateKind kind)
    {
        var text = Words(kind, RepoOperationDetails.None, "a.txt").ToPlain();

        Assert.DoesNotContain("null", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("()", text, StringComparison.Ordinal);
        Assert.DoesNotContain("  ", text, StringComparison.Ordinal);
    }
}
