using cGitDiff.Core.Diff;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Safety;
using cGitDiff.Stash;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Pickers;

public sealed class StashPickerViewModelTests : IDisposable
{
    private readonly PickerTestKit kit = new();
    private readonly StashPickerViewModel picker;

    public StashPickerViewModelTests()
    {
        picker = kit.CreateStashPicker();
        kit.Stashes.Entries.Add(PickerData.Stash(0, "WIP on main: fix the thing", "main"));
        kit.Stashes.Entries.Add(PickerData.Stash(1, "experiment", null));
        kit.Stashes.Files.Add(new DiffFileChange("src/a.cs", null, DiffFileChangeStatus.Modified, false, null, null, 1, 0));
        kit.Stashes.Files.Add(new DiffFileChange("src/b.cs", null, DiffFileChangeStatus.Added, false, null, null, 1, 0));
    }

    public void Dispose()
    {
        picker.Dispose();
        kit.Dispose();
    }

    private async Task OpenAsync()
    {
        kit.Focus("repo");
        await picker.ReloadAsync();
        picker.OpenCommand.Execute(null);
        await picker.ReloadAsync();
    }

    [Fact]
    public async Task TheStashPicker_HasNoAddButton_SoItsAddCommandDoesNothing_WhileThePaletteStillStashes()
    {
        kit.Focus("repo");
        kit.Dialogs.CustomResult = false;

        await picker.AddCommand.ExecuteAsync(null);

        Assert.False(picker.HasAdd);
        Assert.Empty(kit.Dialogs.Customs);

        var palette = new StashPaletteCommands(kit.StashActions, picker).GetCommands().Single(command => command.Id == "stash.push");
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)palette.Command).ExecuteAsync(null);

        Assert.Equal("Stash changes", kit.Dialogs.Customs.Single().Title);
    }

    [Fact]
    public async Task TheButton_ShowsHowManyStashesThereAre_EvenWhileClosed()
    {
        kit.Focus("repo");

        await picker.ReloadAsync();

        Assert.Equal(2, picker.Count);
        Assert.True(picker.HasStashes);
        Assert.False(picker.IsOpen);
        Assert.Contains("2", picker.ButtonToolTip, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenAStashIsAdded_TheCountFollowsARefsChange()
    {
        kit.Focus("repo");
        await picker.ReloadAsync();
        kit.Stashes.Entries.Add(PickerData.Stash(2, "third", "main"));

        kit.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await picker.ReloadAsync();

        Assert.Equal(3, picker.Count);
    }

    [Fact]
    public async Task NoStashes_HidesTheCount()
    {
        kit.Stashes.Entries.Clear();
        kit.Focus("repo");

        await picker.ReloadAsync();

        Assert.False(picker.HasStashes);
    }

    [Fact]
    public async Task TheRows_ShowTheMessage_TheBranch_AndTheAge()
    {
        await OpenAsync();

        var first = picker.Items[0].Row;
        var detached = picker.Items[1].Row;

        Assert.Equal("WIP on main: fix the thing", first.Label);
        Assert.Contains("main", first.Badges.Single().Text, StringComparison.Ordinal);
        Assert.Contains("ago", first.Badges.Single().Text, StringComparison.Ordinal);
        Assert.Contains("detached HEAD", detached.Badges.Single().Text, StringComparison.Ordinal);
        Assert.Equal($"WIP on main: fix the thing{Environment.NewLine}stash@{{0}}, a click pops it", first.ToolTip);
    }

    [Fact]
    public async Task TheFilter_MatchesTheMessageAndTheBranch()
    {
        await OpenAsync();

        picker.Filter = "experi";
        Assert.Equal("experiment", Assert.Single(picker.Items).Row.Label);

        picker.Filter = "main";
        Assert.Equal("WIP on main: fix the thing", Assert.Single(picker.Items).Row.Label);
    }

    [Fact]
    public async Task TheFileListOfATooltip_IsReadOnlyWhenHovered_AndOnlyOncePerStash()
    {
        await OpenAsync();
        var item = picker.Items[0];
        Assert.Equal(0, kit.Stashes.FileReads);

        picker.RequestToolTip(item);
        await PickerWait.UntilAsync(() => item.ToolTip.Contains("src/a.cs", StringComparison.Ordinal));
        picker.RequestToolTip(item);
        await Task.Delay(TimeSpan.FromMilliseconds(100));

        Assert.Contains("src/b.cs", item.ToolTip, StringComparison.Ordinal);
        Assert.Equal(1, kit.Stashes.FileReads);
    }

    [Fact]
    public void AToolTipWithManyFiles_ListsTheFirstEight_ThenHowManyMore()
    {
        using var many = new PickerTestKit();
        for (var number = 0; number < 12; number++)
        {
            many.Stashes.Files.Add(new DiffFileChange($"f{number}.txt", null, DiffFileChangeStatus.Modified, false, null, null, 1, 0));
        }

        many.Stashes.Entries.Add(PickerData.Stash(0, "big", "main"));
        using var bigPicker = many.CreateStashPicker();
        many.Focus("repo");
        TestAsync.Run(bigPicker.ReloadAsync());
        bigPicker.OpenCommand.Execute(null);
        TestAsync.Run(bigPicker.ReloadAsync());
        var item = bigPicker.Items[0];

        bigPicker.RequestToolTip(item);
        TestAsync.Run(PickerWait.UntilAsync(() => item.ToolTip.Contains("more", StringComparison.Ordinal)));

        Assert.Contains("f7.txt", item.ToolTip, StringComparison.Ordinal);
        Assert.DoesNotContain("f8.txt", item.ToolTip, StringComparison.Ordinal);
        Assert.Contains("… 4 more", item.ToolTip, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ClickingARow_PopsThatStash_AndClosesThePicker()
    {
        await OpenAsync();

        await picker.ActivateCommand.ExecuteAsync(picker.Items[1]);

        Assert.Equal(["pop 1"], kit.Stashes.Calls);
        Assert.False(picker.IsOpen);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Kind == ToastKind.Success);
    }

    [Fact]
    public async Task AConflictingPop_SaysGitKeptTheStash_InsteadOfClaimingSuccess()
    {
        kit.Stashes.PopOutcome = MergeOperationOutcome.Stopped;
        await OpenAsync();

        await picker.ActivateCommand.ExecuteAsync(picker.Items[0]);

        var toast = Assert.Single(kit.Toasts.Toasts);
        Assert.Equal(ToastKind.Warning, toast.Kind);
        Assert.Contains("Git kept the stash", toast.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(kit.Stashes.Calls, call => call.StartsWith("drop", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheMenu_HasShowPopApplyBranchAndDrop_WithDropAsTheDangerItem()
    {
        await OpenAsync();

        var menu = picker.BuildMenuFor(picker.Items[0]).Where(item => !item.IsSeparator).ToList();

        Assert.Equal(["Show changes…", "Pop", "Apply", "Branch from stash…", "Drop…"], menu.Select(item => item.Header));
        Assert.True(menu[^1].IsDanger);
    }

    [Fact]
    public async Task ApplyFromTheMenu_ClosesThePicker_AndKeepsTheStash()
    {
        await OpenAsync();
        var apply = picker.BuildMenuFor(picker.Items[0]).Single(item => item.Header == "Apply");

        apply.Command!.Execute(null);

        await PickerWait.UntilAsync(() => kit.Stashes.Calls.Count > 0);
        Assert.False(picker.IsOpen);
        Assert.Equal(["apply 0"], kit.Stashes.Calls);
    }

    [Fact]
    public async Task Drop_AsksForAConfirmation_AndDropsOnlyWhenConfirmed()
    {
        kit.Dialogs.DangerResult = false;
        kit.Focus("repo");
        await picker.ReloadAsync();

        await kit.StashActions.DropAsync(kit.Stashes.Entries[0]);
        Assert.Empty(kit.Stashes.Calls);

        kit.Dialogs.DangerResult = true;
        await kit.StashActions.DropAsync(kit.Stashes.Entries[0]);
        Assert.Equal(["drop 0"], kit.Stashes.Calls);
    }

    [Fact]
    public async Task Drop_WithTheConfirmToggleOff_DropsWithoutAsking()
    {
        kit.Settings.Store.Update<SafetySettings>(settings => settings with { ConfirmDropStash = false });
        kit.Focus("repo");

        await kit.StashActions.DropAsync(kit.Stashes.Entries[0]);

        Assert.Empty(kit.Dialogs.Dangers);
        Assert.Equal(["drop 0"], kit.Stashes.Calls);
    }

    [Fact]
    public async Task BranchFromStash_ValidatesTheName_AndCreatesAndPops()
    {
        kit.Focus("repo");
        kit.Dialogs.PromptAnswer = "rescue";

        await kit.StashActions.BranchAsync(kit.Stashes.Entries[1]);

        Assert.Equal(["branch 1 rescue"], kit.Stashes.Calls);
        Assert.NotNull(kit.Dialogs.LastPromptValidate!("bad name"));
        Assert.Null(kit.Dialogs.LastPromptValidate("rescue"));
    }

    [Fact]
    public async Task TheStashDialog_PassesTheMessageAndUntrackedChoice_AndMapsABlankMessageToNull()
    {
        kit.Focus("repo");
        kit.Dialogs.FillCustom = content => ((StashCreateDialogViewModel)content).Message = "half done";

        await kit.StashActions.StashChangesAsync();
        kit.Dialogs.FillCustom = content =>
        {
            var dialog = (StashCreateDialogViewModel)content;
            dialog.Message = "  ";
            dialog.IncludeUntracked = false;
        };

        await kit.StashActions.StashChangesAsync();

        Assert.Equal(["push half done untracked=True", "push  untracked=False"], kit.Stashes.Calls);
        Assert.Equal(2, kit.Toasts.ActionToasts.Count(toast => toast.Text == "Changes stashed."));
    }

    [Fact]
    public async Task AStashJustMade_OffersAPopOnItsToast_ThatPopsItWhileItIsStillListed()
    {
        kit.Focus("repo");
        var created = kit.Stashes.Entries[0];

        await kit.StashActions.StashChangesAsync();

        var offered = Assert.Single(kit.Toasts.ActionToasts);
        Assert.Equal(ToastKind.Success, offered.Kind);
        Assert.Equal("Pop", offered.Action.Label);
        offered.Action.Invoke();
        await global::cGitDiff.Tests.Blame.BlameWait.UntilAsync(() => kit.Stashes.Calls.Contains($"pop {created.Index}"));
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text == "Stash popped.");
    }

    [Fact]
    public async Task ThePopOfTheToast_SaysSoWhenTheStashIsNoLongerListed_AndPopsNothing()
    {
        kit.Focus("repo");
        var created = kit.Stashes.Entries[0];
        kit.Stashes.Entries.Clear();

        await kit.StashActions.PopCreatedAsync(created);

        Assert.DoesNotContain(kit.Stashes.Calls, call => call.StartsWith("pop", StringComparison.Ordinal));
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Kind == ToastKind.Info && toast.Text.Contains("no longer in the stash list", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheShowChangesDialog_AddsApplyAsItsSecondButton_ThatMarksTheChoiceAndConfirms()
    {
        kit.Focus("repo");
        kit.Dialogs.CustomResult = false;

        await kit.StashActions.ShowChangesAsync(kit.Stashes.Entries[0]);

        var request = Assert.Single(kit.Dialogs.Customs);
        var dialog = (StashChangesDialogViewModel)request.Content;
        Assert.Equal("Apply", request.SecondaryText);
        Assert.True(request.SecondaryConfirms);
        Assert.Equal(StashDialogChoice.Pop, dialog.Choice);

        request.SecondaryAction!();

        Assert.Equal(StashDialogChoice.Apply, dialog.Choice);
    }

    [Fact]
    public async Task ShowChanges_ListsTheFiles_AndShowsTheFirstDiff_ReadOnly()
    {
        kit.Focus("repo");
        StashChangesDialogViewModel? dialog = null;
        kit.Dialogs.FillCustom = content => dialog = (StashChangesDialogViewModel)content;
        kit.Dialogs.CustomResult = false;

        await kit.StashActions.ShowChangesAsync(kit.Stashes.Entries[0]);

        Assert.NotNull(dialog);
        Assert.Equal(["src/a.cs", "src/b.cs"], dialog.Files.Select(file => file.Path));
        Assert.Equal("2 files", dialog.Summary);
        Assert.Equal([$"StashCommit {{ Id = {kit.Stashes.Entries[0].Id} }} src/a.cs"], kit.Diffs.Shown);
        Assert.True(dialog.Diff.IsReadOnly);
        Assert.Empty(kit.Stashes.Calls);
    }

    [Fact]
    public async Task ShowChanges_TitlesTheDialogWithADot_AndHeadsItWithTheBranchTheBaseCommitAndTheDate()
    {
        kit.Focus("repo");
        var stash = kit.Stashes.Entries[0];
        kit.HistoryLog.Subjects[$"{stash.Id}^1"] = "Base commit subject";
        StashChangesDialogViewModel? dialog = null;
        kit.Dialogs.FillCustom = content => dialog = (StashChangesDialogViewModel)content;
        kit.Dialogs.CustomResult = false;

        await kit.StashActions.ShowChangesAsync(stash);

        Assert.Equal("stash@{0} \u00b7 WIP on main: fix the thing", kit.Dialogs.Customs.Single().Title);
        Assert.StartsWith("On main \u00b7 based on ", dialog!.Header, StringComparison.Ordinal);
        Assert.Contains("Base commit subject", dialog.Header, StringComparison.Ordinal);
        Assert.EndsWith(stash.Time.LocalDateTime.ToString("g"), dialog.Header, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ShowChanges_OfAStashOnADetachedHead_SaysSo_AndSurvivesAMissingBaseCommit()
    {
        kit.Focus("repo");
        StashChangesDialogViewModel? dialog = null;
        kit.Dialogs.FillCustom = content => dialog = (StashChangesDialogViewModel)content;
        kit.Dialogs.CustomResult = false;

        await kit.StashActions.ShowChangesAsync(kit.Stashes.Entries[1]);

        Assert.StartsWith("On detached HEAD \u00b7 ", dialog!.Header, StringComparison.Ordinal);
        Assert.DoesNotContain("based on", dialog.Header, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ShowChanges_ThenTheApplyButton_AppliesAndKeepsTheStash_WhileTheConfirmButtonPops()
    {
        kit.Focus("repo");
        kit.Dialogs.FillCustom = content => ((StashChangesDialogViewModel)content).ChooseApply();

        await kit.StashActions.ShowChangesAsync(kit.Stashes.Entries[0]);

        Assert.Equal(["apply 0"], kit.Stashes.Calls);
    }

    [Fact]
    public void TheDialogFileList_ShowsTheBareFileName_AndTheLetterTheBadgeStyleKeysOn()
    {
        var file = new cGitDiff.Core.Diff.DiffFileChange("src/deep/a.cs", null, cGitDiff.Core.Diff.DiffFileChangeStatus.Added, false, null, null, 1, 0);
        var name = new StashFileNameConverter();
        var letter = new StashStatusLetterConverter();

        Assert.Equal("a.cs", name.Convert(file, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("A", letter.Convert(file, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("D", StashStatusLetterConverter.LetterOf(cGitDiff.Core.Diff.DiffFileChangeStatus.Deleted));
        Assert.Equal("R", StashStatusLetterConverter.LetterOf(cGitDiff.Core.Diff.DiffFileChangeStatus.Renamed));
        Assert.Equal("M", StashStatusLetterConverter.LetterOf(cGitDiff.Core.Diff.DiffFileChangeStatus.TypeChanged));
    }

    [Fact]
    public async Task ShowChanges_ThenPop_PopsTheStash()
    {
        kit.Focus("repo");

        await kit.StashActions.ShowChangesAsync(kit.Stashes.Entries[0]);

        Assert.Equal(["pop 0"], kit.Stashes.Calls);
    }

    [Theory]
    [InlineData(5, "just now")]
    [InlineData(90, "1 minute ago")]
    [InlineData(7200, "2 hours ago")]
    [InlineData(172800, "2 days ago")]
    [InlineData(5184000, "2 months ago")]
    [InlineData(63072000, "2 years ago")]
    public void TheAge_UsesTheLargestUnit(int seconds, string expected)
    {
        var now = DateTimeOffset.UnixEpoch.AddYears(10);

        Assert.Equal(expected, StashAge.Format(now.AddSeconds(-seconds), now));
    }
}
