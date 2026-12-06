using cGitDiff.Branch;
using cGitDiff.Core.Branch;
using cGitDiff.Core.Merge;

namespace cGitDiff.Tests.Pickers;

public sealed class BranchDialogTests
{
    private static readonly string[] Existing = ["main", "feature/x"];
    private static readonly string[] Remotes = ["origin/main"];

    [Theory]
    [InlineData("feature/my-change")]
    [InlineData("release-2.1")]
    [InlineData("2346-research")]
    [InlineData("a")]
    public void ValidNames_Pass(string name)
    {
        Assert.Null(BranchNameRules.Validate(name, Existing));
    }

    [Theory]
    [InlineData("", "Enter a branch name.")]
    [InlineData("two words", "spaces")]
    [InlineData("a~b", "cannot contain any of")]
    [InlineData("a^b", "cannot contain any of")]
    [InlineData("a:b", "cannot contain any of")]
    [InlineData("a?b", "cannot contain any of")]
    [InlineData("a*b", "cannot contain any of")]
    [InlineData("a[b", "cannot contain any of")]
    [InlineData("a\\b", "cannot contain any of")]
    [InlineData("a..b", "..")]
    [InlineData("a//b", "//")]
    [InlineData("a@{b", "@{")]
    [InlineData("@", "@")]
    [InlineData("-lead", "start with -")]
    [InlineData("/lead", "start with -")]
    [InlineData("trail/", "end with /")]
    [InlineData("trail.", "end with /")]
    [InlineData("a/.hidden", "start with a dot")]
    [InlineData("a/b.lock", "end with .lock")]
    [InlineData("main", "already exists")]
    public void InvalidNames_AreRefused_WithAPlainReason(string name, string reasonPart)
    {
        var problem = BranchNameRules.Validate(name, Existing);

        Assert.NotNull(problem);
        Assert.Contains(reasonPart, problem, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNewBranchDialog_ConfirmsOnlyWithAValidName_AndAStartPoint()
    {
        var dialog = new BranchCreateDialogViewModel(Existing, Remotes, "HEAD");

        Assert.False(dialog.CanConfirm);
        Assert.Null(dialog.Error);

        dialog.Name = "bad name";
        Assert.False(dialog.CanConfirm);
        Assert.NotNull(dialog.Error);

        dialog.Name = "feature/ok";
        Assert.True(dialog.CanConfirm);

        dialog.StartPoint = "  ";
        Assert.False(dialog.CanConfirm);
    }

    [Fact]
    public void TheNewBranchDialog_OffersTrackingOnlyForARemoteStartPoint_AndNeverTracksByDefault()
    {
        var dialog = new BranchCreateDialogViewModel(Existing, Remotes, "origin/main") { Name = "mine" };

        Assert.True(dialog.IsRemoteStart);
        Assert.Contains("origin/main", dialog.TrackText, StringComparison.Ordinal);
        Assert.Equal(BranchTrackMode.None, dialog.ToRequest().TrackMode);

        dialog.Track = true;
        Assert.Equal(BranchTrackMode.Track, dialog.ToRequest().TrackMode);

        dialog.StartPoint = "HEAD";
        Assert.False(dialog.IsRemoteStart);
        Assert.Equal(BranchTrackMode.None, dialog.ToRequest().TrackMode);
    }

    [Fact]
    public void TheNewBranchDialog_SwitchesToTheNewBranchByDefault()
    {
        var request = new BranchCreateDialogViewModel(Existing, Remotes, "abc123") { Name = "x" }.ToRequest();

        Assert.True(request.Checkout);
        Assert.Equal("abc123", request.StartPoint);
    }

    [Fact]
    public void TheMergeDialog_PreselectsTheClickedBranch_ElseDevelop_ElseTheFirst()
    {
        string[] targets = ["alpha", "develop", "origin/x"];

        Assert.Equal("origin/x", new BranchIntegrateDialogViewModel(BranchIntegrateKind.Merge, "main", targets, "origin/x").SelectedTarget);
        Assert.Equal("develop", new BranchIntegrateDialogViewModel(BranchIntegrateKind.Merge, "main", targets, null).SelectedTarget);
        Assert.Equal("alpha", new BranchIntegrateDialogViewModel(BranchIntegrateKind.Merge, "main", ["alpha", "beta"], "gone").SelectedTarget);
        Assert.Null(new BranchIntegrateDialogViewModel(BranchIntegrateKind.Merge, "main", [], null).SelectedTarget);
        Assert.False(new BranchIntegrateDialogViewModel(BranchIntegrateKind.Merge, "main", [], null).CanConfirm);
    }

    [Fact]
    public void TheMergeDialog_StartsWithFastForward_AndOneStrategyIsAlwaysPicked()
    {
        var dialog = new BranchIntegrateDialogViewModel(BranchIntegrateKind.Merge, "main", ["a"], null);

        Assert.Equal(MergeMode.Ff, dialog.Mode);
        dialog.IsSquash = true;
        Assert.Equal(MergeMode.Squash, dialog.Mode);
        Assert.False(dialog.IsFastForward);
        dialog.IsNoFastForward = true;
        Assert.Equal(MergeMode.NoFf, dialog.Mode);
        Assert.False(dialog.IsSquash);
    }

    [Fact]
    public void TheDialogTitles_NameTheCurrentBranch_AndTheKind()
    {
        var merge = new BranchIntegrateDialogViewModel(BranchIntegrateKind.Merge, "main", ["a"], null);
        var rebase = new BranchIntegrateDialogViewModel(BranchIntegrateKind.Rebase, null, ["a"], null);

        Assert.Equal("Merge into main", merge.Title);
        Assert.True(merge.IsMerge);
        Assert.Equal("Rebase HEAD", rebase.Title);
        Assert.False(rebase.IsMerge);
    }
}
