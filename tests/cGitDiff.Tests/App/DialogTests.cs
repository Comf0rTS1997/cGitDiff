using cGitDiff.Core.Git;
using cGitDiff.Dialogs;

namespace cGitDiff.Tests.App;

public sealed class DialogTests
{
    [Fact]
    public void ThePrompt_ValidatesAsTheUserTypes_AndTellsTheDialogWhenItMayConfirm()
    {
        var model = new DialogPromptViewModel("Name", string.Empty, text => text.Length == 0 ? "Enter a name." : null);
        var gateChanges = 0;
        model.PropertyChanged += (_, e) => gateChanges += e.PropertyName == nameof(IDialogConfirmGate.CanConfirm) ? 1 : 0;

        Assert.False(model.CanConfirm);

        model.Text = "feature";

        Assert.True(model.CanConfirm);
        Assert.Null(model.Error);
        Assert.Equal(1, gateChanges);

        model.Text = string.Empty;

        Assert.False(model.CanConfirm);
        Assert.Equal("Enter a name.", model.Error);
    }

    [Fact]
    public void TheChoice_StartsOnTheInitialIndex_AndFollowsTheSelection()
    {
        var model = new DialogChoiceViewModel("How?", [new DialogChoice("Fast-forward", "Only moves the pointer"), new DialogChoice("Merge commit", null)], 1);

        Assert.True(model.HasMessage);
        Assert.Equal(1, model.SelectedIndex);
        Assert.True(model.Items[0].HasDescription);
        Assert.False(model.Items[1].HasDescription);

        model.Items[1].IsSelected = false;
        Assert.Equal(-1, model.SelectedIndex);

        model.Items[0].IsSelected = true;
        Assert.Equal(0, model.SelectedIndex);
    }

    [Fact]
    public void TheMessage_CopiesItsDetails_AndOnlyWhenThereAreSome()
    {
        var clipboard = new FakeClipboard();
        var withDetails = new DialogMessageViewModel("Failed", ["a.txt", "b.txt"], "git push\nexit code 1", clipboard);
        var without = new DialogMessageViewModel("Sure?", [], null, clipboard);

        Assert.True(withDetails.HasItems);
        Assert.True(withDetails.HasDetails);
        Assert.False(without.HasItems);
        Assert.False(without.HasDetails);
        Assert.False(without.CopyDetailsCommand.CanExecute(null));

        withDetails.CopyDetailsCommand.Execute(null);

        Assert.Equal(["git push\nexit code 1"], clipboard.Copied);
    }

    [Fact]
    public void AnErrorFromGit_ShowsItsFirstMeaningfulLine_WithTheCommandAndStderrAsDetails()
    {
        var error = new GitError(["fetch", "--prune"], 128, "hint: ignore\nfatal: unable to access 'x': timeout\nmore");

        var request = ErrorDialogRequest.FromException("Fetch failed", error);

        Assert.Equal("Fetch failed", request.Title);
        Assert.Equal("unable to access 'x': timeout", request.Message);
        Assert.StartsWith("git fetch --prune", request.Details);
        Assert.Contains("exit code 128", request.Details);
        Assert.Contains("more", request.Details);
    }

    [Fact]
    public void AnOtherError_ShowsItsMessage_WithoutDetails()
    {
        var request = ErrorDialogRequest.FromException("Save failed", new IOException("Disk is full."));

        Assert.Equal("Disk is full.", request.Message);
        Assert.Null(request.Details);
    }
}