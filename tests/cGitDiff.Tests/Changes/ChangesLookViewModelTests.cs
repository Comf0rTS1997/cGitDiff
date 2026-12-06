using cGitDiff.Changes;
using cGitDiff.Core.Git;
using cGitDiff.Core.Status;
using cGitDiff.Menus;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Changes;

/// <summary>The wording, labels and menu shape of the Changes page, as the demo has them.</summary>
public sealed class ChangesLookViewModelTests : IDisposable
{
    private readonly ChangesTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public async Task The_message_label_stays_Summary_while_amending_and_becomes_the_merge_label_during_a_merge()
    {
        ChangesCommitViewModel commit = host.CreateCommit();
        host.Commits.LastMessage = "Earlier summary";
        commit.ApplyStatus(new StatusBranchHeader("feature/x", GitObjectId.Empty, null, 0, 0), new ChangesCounts(0, 1, 0, 0, 0), false);

        await commit.ToggleAmendCommand.ExecuteAsync(null);

        Assert.True(commit.IsAmend);
        Assert.Equal("Summary", commit.MessageLabel);
        commit.ApplyStatus(new StatusBranchHeader("feature/x", GitObjectId.Empty, null, 0, 0), new ChangesCounts(0, 1, 0, 0, 0), true);
        Assert.Equal("Merge commit message", commit.MessageLabel);
    }

    [Fact]
    public void The_summary_placeholder_says_when_head_is_detached()
    {
        ChangesCommitViewModel commit = host.CreateCommit();
        commit.ApplyStatus(new StatusBranchHeader("main", GitObjectId.Empty, null, 0, 0), new ChangesCounts(0, 1, 0, 0, 0), false);
        Assert.Equal("Summary (required)", commit.SummaryPlaceholder);

        commit.ApplyStatus(new StatusBranchHeader(null, GitObjectId.Empty, null, 0, 0), new ChangesCounts(0, 1, 0, 0, 0), false);

        Assert.Equal("Summary — HEAD is detached", commit.SummaryPlaceholder);
    }

    [Fact]
    public void The_commit_menu_starts_with_the_heading_Commit_button_above_the_two_radio_items()
    {
        ChangesCommitViewModel commit = host.CreateCommit();

        IReadOnlyList<MenuItemModel> menu = commit.BuildMenu();

        Assert.True(menu[0].IsHeading);
        Assert.Equal("Commit button", menu[0].Header);
        Assert.Equal(["Commit", "Commit and push"], menu.Skip(1).Take(2).Select(item => item.Header).ToArray());
        Assert.All(menu.Skip(1).Take(2), item => Assert.NotNull(item.RadioGroup));
    }

    [Fact]
    public async Task The_selection_menu_leads_with_its_own_heading_before_every_other_item()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        vm.SelectItem(vm.Items.OfType<ChangesFileItem>().First(file => file.Path == "a.txt"), false, false);
        vm.SelectItem(vm.Items.OfType<ChangesFileItem>().First(file => file.Path == "b.txt"), false, true);

        IReadOnlyList<MenuItemModel> menu = vm.BuildFileMenu(vm.Items.OfType<ChangesFileItem>().First(file => file.Path == "b.txt"));

        Assert.True(menu[0].IsHeading);
        Assert.Equal("2 files selected", menu[0].Header);
        Assert.DoesNotContain(menu.Skip(1), item => item.IsHeading);
    }

    [Fact]
    public async Task View_history_goes_to_the_history_page()
    {
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        await vm.ShowHistoryCommand.ExecuteAsync(null);

        (WorkspacePageKey key, object? parameter) = Assert.Single(host.Navigator.Navigations);
        Assert.Equal(WorkspacePageKeys.History, key);
        Assert.Null(parameter);
    }

    [Fact]
    public async Task The_clean_page_names_the_worktree_folder()
    {
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        Assert.True(vm.IsClean);
        Assert.Equal(host.Repo.WorktreeRoot, vm.RepoPath);
    }

    [Fact]
    public async Task The_list_and_tree_switch_has_exactly_one_side_on()
    {
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        Assert.True(vm.ShowAsList);
        Assert.False(vm.ShowAsTree);

        vm.ShowTreeCommand.Execute(null);

        Assert.False(vm.ShowAsList);
        Assert.True(vm.ShowAsTree);
    }

    [Fact]
    public async Task The_conflict_card_names_the_file_in_its_headline()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Conflicted("src/merge me.cs"));
        ChangesViewModel vm = host.CreateViewModel();

        await vm.ActivateAsync(null, CancellationToken.None);

        Assert.True(vm.PrimaryIsConflict);
        Assert.Equal("merge me.cs has conflicts", vm.ConflictTitle);
    }

    [Fact]
    public async Task Only_files_and_folders_are_rows_that_react_to_the_mouse()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("src/a.cs"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        vm.ShowTreeCommand.Execute(null);

        Assert.All(vm.Items.OfType<ChangesGroupHeaderItem>(), header => Assert.False(header.IsRow));
        Assert.All(vm.Items.OfType<ChangesPlaceholderItem>(), placeholder => Assert.False(placeholder.IsRow));
        Assert.True(vm.Items.OfType<ChangesFolderItem>().Single().IsRow);
        Assert.True(vm.Items.OfType<ChangesFolderItem>().Single().IsFolder);
        Assert.True(vm.Items.OfType<ChangesFileItem>().Single().IsRow);
    }

    [Fact]
    public void A_file_row_shows_the_button_that_matches_its_group_and_a_conflict_shows_none()
    {
        var unstaged = new ChangesFileItem(ChangesGroupKind.Unstaged, ChangesEntries.Unstaged("a.txt"), 0, null);
        var staged = new ChangesFileItem(ChangesGroupKind.Staged, ChangesEntries.Staged("a.txt"), 0, null);
        var conflict = new ChangesFileItem(ChangesGroupKind.Conflicts, ChangesEntries.Conflicted("a.txt"), 0, null);

        Assert.True(unstaged.ShowsStageButton);
        Assert.False(unstaged.ShowsUnstageButton);
        Assert.True(staged.ShowsUnstageButton);
        Assert.False(staged.ShowsStageButton);
        Assert.False(conflict.CanToggleStage);
        Assert.False(conflict.ShowsStageButton);
        Assert.False(conflict.ShowsUnstageButton);
    }
}
