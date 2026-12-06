using cGitDiff.Dialogs;
using cGitDiff.Safety;
using cGitDiff.Settings;

namespace cGitDiff.Tests.App;

public sealed class SafetyTests : IDisposable
{
    private readonly string folder = TempDirectory.Create("safety");
    private readonly SettingsHolder settings;
    private readonly FakeDialogService dialogs = new();
    private readonly SafetyGuard guard;

    public SafetyTests()
    {
        settings = new SettingsHolder(folder);
        guard = new SafetyGuard(settings.Store, dialogs);
    }

    public void Dispose()
    {
        settings.Dispose();
        TempDirectory.Delete(folder);
    }

    [Theory]
    [InlineData("main", true)]
    [InlineData("MASTER", true)]
    [InlineData("develop", true)]
    [InlineData("release-2.1", true)]
    [InlineData("release", false)]
    [InlineData("maintenance", false)]
    [InlineData("feature/main", false)]
    public void DefaultPatterns_ProtectTheLongLivedBranches(string branch, bool expected)
    {
        Assert.Equal(expected, guard.IsProtectedBranch(branch));
    }

    [Theory]
    [InlineData("rel*", "release-1", true)]
    [InlineData("*", "anything", true)]
    [InlineData("a.b", "aXb", false)]
    [InlineData("  ", "main", false)]
    public void APattern_MatchesWithStarAsAnyRun_AndEverythingElseLiteral(string pattern, string branch, bool expected)
    {
        Assert.Equal(expected, SafetyBranchPatterns.IsMatch(pattern, branch));
    }

    [Fact]
    public async Task AnUnprotectedBranch_NeverAsks()
    {
        Assert.True(await guard.ConfirmProtectedBranchAsync("feature/x", "commit"));
        Assert.Empty(dialogs.Confirms);
    }

    [Fact]
    public async Task AProtectedBranch_AsksAndFollowsTheAnswer()
    {
        dialogs.ConfirmResult = false;

        Assert.False(await guard.ConfirmProtectedBranchAsync("main", "commit to it"));

        var request = Assert.Single(dialogs.Confirms);
        Assert.Contains("main", request.Message);
        Assert.Contains("commit to it", request.Message);
    }

    [Fact]
    public async Task ADestructiveAction_AsksWithTheDangerDialog_UnlessItsToggleIsOff()
    {
        var request = new DangerDialogRequest("Discard", "3 files lose changes.", "Discard", "Cancel");
        dialogs.DangerResult = false;

        Assert.False(await guard.ConfirmDestructiveAsync(SafetyAction.Discard, request));
        Assert.Single(dialogs.Dangers);

        settings.Store.Update<SafetySettings>(current => current with { ConfirmDiscard = false });
        Assert.True(await guard.ConfirmDestructiveAsync(SafetyAction.Discard, request));
        Assert.Single(dialogs.Dangers);
    }

    [Fact]
    public async Task DeletingARemoteRef_FollowsItsOwnToggle_NotTheLocalBranchOne()
    {
        var request = new DangerDialogRequest("Delete on server", "Gone for everyone.", "Delete", "Cancel");
        settings.Store.Update<SafetySettings>(current => current with { ConfirmDeleteBranch = false });

        await guard.ConfirmDestructiveAsync(SafetyAction.DeleteRemoteRef, request);
        Assert.Single(dialogs.Dangers);

        settings.Store.Update<SafetySettings>(current => current with { ConfirmDeleteRemoteRef = false });
        Assert.True(await guard.ConfirmDestructiveAsync(SafetyAction.DeleteRemoteRef, request));
        Assert.Single(dialogs.Dangers);
    }

    [Fact]
    public async Task AHardReset_AlwaysAsks_WhateverTheSettingsSay()
    {
        settings.Store.Update<SafetySettings>(current => current with { ConfirmDiscard = false, ConfirmClean = false, ConfirmForcePush = false });
        dialogs.DangerResult = false;

        var proceeded = await guard.ConfirmDestructiveAsync(SafetyAction.HardReset, new DangerDialogRequest("Reset", "Loses work.", "Reset", "Cancel"));

        Assert.False(proceeded);
        Assert.Single(dialogs.Dangers);
    }
}