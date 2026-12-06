using System.Windows.Input;
using cGitDiff.AppModes;
using cGitDiff.Changes;
using cGitDiff.Conflict;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Tests.App;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Changes;

public sealed class ChangesViewModelTests : IDisposable
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    private readonly ChangesTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public async Task Loads_the_status_into_one_flat_list_in_group_order()
    {
        host.Status.Status = ChangesEntries.Status("feature/x", ChangesEntries.Unstaged("u.txt"), ChangesEntries.Staged("s.txt"), ChangesEntries.Conflicted("c.txt"));
        ChangesViewModel vm = host.CreateViewModel();

        await vm.ActivateAsync(null, CancellationToken.None);

        Assert.Equal(["Conflicts (1)", "c.txt", "Staged (1)", "s.txt", "Unstaged (1)", "u.txt"], Describe(vm));
        Assert.Equal(new ChangesCounts(1, 1, 1, 1, 0), vm.Counts);
        Assert.Equal(1, vm.Commit.StagedCount);
        Assert.Equal(1, vm.Commit.ConflictCount);
        Assert.Equal("feature/x", vm.Commit.BranchName);
        Assert.False(vm.IsClean);
    }

    [Fact]
    public async Task Asks_for_the_lfs_marks_once_per_refresh_and_not_per_row()
    {
        host.Status.Status = ChangesEntries.Status("main", [.. Enumerable.Range(0, 500).Select(i => ChangesEntries.Unstaged($"f{i}.bin"))]);
        host.Lfs.Marks["f1.bin"] = new LfsMark(true, null, false);
        ChangesViewModel vm = host.CreateViewModel();

        await vm.ActivateAsync(null, CancellationToken.None);
        await vm.PendingMarks;

        Assert.Equal(1, host.Lfs.Calls);
        Assert.True(vm.Items.OfType<ChangesFileItem>().Single(file => file.Path == "f1.bin").IsLfs);
    }

    [Fact]
    public async Task Shows_the_list_before_the_lfs_marks_arrive_and_then_updates_the_same_rows_in_place()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.bin"), ChangesEntries.Unstaged("b.txt"));
        host.Lfs.Marks["a.bin"] = new LfsMark(true, "Alice", false);
        host.Lfs.Gate = new TaskCompletionSource();
        ChangesViewModel vm = host.CreateViewModel();

        await vm.ActivateAsync(null, CancellationToken.None);
        ChangesFileItem before = File(vm, "a.bin");

        Assert.False(vm.PendingMarks.IsCompleted);
        Assert.False(before.IsLfs);
        var changed = new List<string?>();
        before.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        host.Lfs.Gate.SetResult();
        await vm.PendingMarks;

        Assert.Same(before, File(vm, "a.bin"));
        Assert.True(before.IsLfs);
        Assert.True(before.IsLocked);
        Assert.Contains(nameof(ChangesFileItem.IsLfs), changed);
        Assert.False(File(vm, "b.txt").IsLfs);
    }

    [Fact]
    public async Task A_second_refresh_keeps_the_badges_it_knows_while_the_new_marks_are_pending()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.bin"));
        host.Lfs.Marks["a.bin"] = new LfsMark(true, null, false);
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        await vm.PendingMarks;
        host.Lfs.Gate = new TaskCompletionSource();

        host.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await WaitUntilAsync(() => host.Lfs.Calls == 2);

        Assert.True(File(vm, "a.bin").IsLfs);
        host.Lfs.Gate.SetResult();
        await vm.PendingMarks;
    }

    [Fact]
    public async Task A_failure_of_the_marks_keeps_the_list_and_says_so()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.bin"));
        host.Lfs.Failure = new GitError(["check-attr"], 128, "fatal: nope");
        ChangesViewModel vm = host.CreateViewModel();

        await vm.ActivateAsync(null, CancellationToken.None);
        await vm.PendingMarks;

        Assert.Single(vm.Items.OfType<ChangesFileItem>());
        Assert.Contains("LFS badges could not be read", vm.StatusError);
    }

    [Fact]
    public async Task Reports_a_clean_working_tree()
    {
        host.Status.Status = ChangesEntries.Status("main");
        ChangesViewModel vm = host.CreateViewModel();

        await vm.ActivateAsync(null, CancellationToken.None);

        Assert.True(vm.IsClean);
        Assert.Null(vm.Selection.Primary);
        Assert.Empty(host.Diffs.Requests);
    }

    [Fact]
    public async Task Shows_the_diff_of_the_default_selection_on_the_side_it_belongs_to()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("u.txt"), ChangesEntries.Staged("s.txt"));
        ChangesViewModel vm = host.CreateViewModel();

        await vm.ActivateAsync(null, CancellationToken.None);

        (DiffTarget target, string path) = Assert.Single(host.Diffs.Requests);
        Assert.IsType<DiffTarget.IndexVsHead>(target);
        Assert.Equal("s.txt", path);
        Assert.Equal("s.txt", vm.DiffHost.Diff.Source!.Path);
        Assert.True(vm.DiffHost.Diff.IsStagingMode);
        Assert.False(vm.DiffHost.HasMessage);
    }

    [Fact]
    public async Task Clicking_an_unstaged_file_loads_the_working_tree_diff()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("u.txt"), ChangesEntries.Staged("s.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        vm.SelectItem(File(vm, "u.txt"), false, false);

        Assert.IsType<DiffTarget.WorkingTreeVsIndex>(host.Diffs.Requests.Last().Target);
        Assert.Equal("u.txt", vm.DiffHost.Diff.Source!.Path);
    }

    [Fact]
    public async Task A_conflicted_file_shows_a_hint_instead_of_a_diff_and_opens_the_resolver_on_request()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Conflicted("c.txt"));
        ChangesViewModel vm = host.CreateViewModel();

        await vm.ActivateAsync(null, CancellationToken.None);

        Assert.Empty(host.Diffs.Requests);
        Assert.True(vm.PrimaryIsConflict);
        Assert.True(vm.DiffHost.HasMessage);

        await vm.OpenPrimaryConflictCommand.ExecuteAsync(null);

        (WorkspacePageKey key, object? parameter) = Assert.Single(host.Navigator.Navigations);
        Assert.Equal(WorkspacePageKeys.Conflict, key);
        Assert.Equal("c.txt", Assert.IsType<ConflictPageRequest>(parameter).Path);
    }

    [Fact]
    public async Task Double_click_on_a_conflict_opens_the_resolver_and_on_a_file_toggles_staging()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Conflicted("c.txt"), ChangesEntries.Unstaged("u.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        await vm.ActivateItemCommand.ExecuteAsync(File(vm, "c.txt"));
        await vm.ActivateItemCommand.ExecuteAsync(File(vm, "u.txt"));

        Assert.Single(host.Navigator.Navigations);
        Assert.Equal(["stage"], host.Staging.Calls);
    }

    [Fact]
    public async Task The_hover_button_stages_an_unstaged_file_and_unstages_a_staged_one()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("u.txt"), ChangesEntries.Staged("s.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        await vm.ToggleStageCommand.ExecuteAsync(File(vm, "u.txt"));
        await vm.ToggleStageCommand.ExecuteAsync(File(vm, "s.txt"));

        Assert.Equal(["stage", "unstage"], host.Staging.Calls);
        Assert.Equal(["u.txt"], host.Staging.Paths[0].ToArray());
        Assert.Equal(["s.txt"], host.Staging.Paths[1].ToArray());
    }

    [Fact]
    public async Task Space_stages_the_selected_unstaged_files_together()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        vm.SelectItem(File(vm, "a.txt"), false, false);
        vm.SelectItem(File(vm, "c.txt"), false, true);

        await vm.ToggleStageSelectionCommand.ExecuteAsync(null);

        Assert.Equal(["a.txt", "b.txt", "c.txt"], host.Staging.Paths[0].ToArray());
    }

    [Fact]
    public async Task Space_unstages_when_the_selection_holds_only_staged_files()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Staged("a.txt"), ChangesEntries.Staged("b.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        vm.SelectItem(File(vm, "b.txt"), false, true);

        await vm.ToggleStageSelectionCommand.ExecuteAsync(null);

        Assert.Equal(["unstage"], host.Staging.Calls);
        Assert.Equal(2, host.Staging.Paths[0].Count);
    }

    [Fact]
    public async Task A_refresh_keeps_the_selected_file()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        vm.SelectItem(File(vm, "b.txt"), false, false);
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"));

        host.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await WaitUntilAsync(() => vm.Items.OfType<ChangesFileItem>().Any(file => file.Path == "c.txt"));

        Assert.Equal("b.txt", vm.Selection.Primary!.Path);
        Assert.True(File(vm, "b.txt").IsPrimary);
    }

    [Fact]
    public async Task A_burst_of_changes_runs_one_status_and_at_most_one_queued_status()
    {
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        int before = host.Status.Calls;
        var held = new TaskCompletionSource();
        host.Status.Gate = held;

        for (int i = 0; i < 6; i++)
        {
            host.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        }

        await WaitUntilAsync(() => host.Status.Calls == before + 1);
        host.Status.Gate = null;
        held.SetResult();
        await WaitUntilAsync(() => host.Status.Calls == before + 2);
        await Task.Delay(100);

        Assert.Equal(before + 2, host.Status.Calls);
    }

    [Fact]
    public async Task Shows_a_readable_error_when_the_status_cannot_be_read_and_recovers_on_the_next_refresh()
    {
        host.Status.Failure = new GitError(["status"], 128, "fatal: not a git repository");
        ChangesViewModel vm = host.CreateViewModel();

        await vm.ActivateAsync(null, CancellationToken.None);

        Assert.True(vm.HasStatusError);
        Assert.Contains("not a git repository", vm.StatusError, StringComparison.Ordinal);

        host.Status.Failure = null;
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"));
        host.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await WaitUntilAsync(() => !vm.HasStatusError);

        Assert.Single(vm.Items.OfType<ChangesFileItem>());
    }

    [Fact]
    public async Task Selects_the_file_named_in_the_navigation_request()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("target.txt"));
        ChangesViewModel vm = host.CreateViewModel();

        await vm.ActivateAsync(new ChangesPageRequest("target.txt"), CancellationToken.None);

        Assert.Equal("target.txt", vm.Selection.Primary!.Path);
        Assert.Equal("target.txt", vm.DiffHost.Diff.Source!.Path);
    }

    [Fact]
    public async Task Filtering_rebuilds_the_list_without_asking_git_again()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("alpha.cs"), ChangesEntries.Unstaged("beta.cs"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        int calls = host.Status.Calls;

        vm.Filter = "alp";

        Assert.Equal(["alpha.cs"], vm.Items.OfType<ChangesFileItem>().Select(file => file.Path).ToArray());
        Assert.Equal(calls, host.Status.Calls);
        Assert.Equal(2, vm.Counts.Unstaged);
    }

    [Fact]
    public async Task The_tree_choice_is_saved_and_lays_the_files_out_under_folders()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("src/a.cs"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        vm.ShowTreeCommand.Execute(null);

        Assert.True(host.State.ShowAsTree);
        Assert.Single(vm.Items.OfType<ChangesFolderItem>());

        ChangesViewModel next = host.CreateViewModel();
        await next.ActivateAsync(null, CancellationToken.None);
        Assert.True(next.ShowAsTree);
    }

    [Fact]
    public async Task Collapsing_a_folder_hides_its_files()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("src/a.cs"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        vm.ShowTreeCommand.Execute(null);

        vm.ToggleFolderCommand.Execute(vm.Items.OfType<ChangesFolderItem>().Single());

        Assert.Empty(vm.Items.OfType<ChangesFileItem>());
        vm.ToggleFolderCommand.Execute(vm.Items.OfType<ChangesFolderItem>().Single());
        Assert.Single(vm.Items.OfType<ChangesFileItem>());
    }

    [Fact]
    public async Task The_splitter_width_is_kept_per_worktree()
    {
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        Assert.Equal(0, vm.ListWidth);

        vm.SaveListWidth(412);

        ChangesViewModel next = host.CreateViewModel();
        await next.ActivateAsync(null, CancellationToken.None);
        Assert.Equal(412, next.ListWidth);

        host.Workspace.Focus(FakeWorkspace.MakeRepo("another-worktree"));
        ChangesViewModel other = host.CreateViewModel();
        await other.ActivateAsync(null, CancellationToken.None);
        Assert.Equal(0, other.ListWidth);
    }

    [Fact]
    public async Task Leaving_the_page_stops_the_refreshes_saves_the_draft_and_detaches_the_commands()
    {
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        Assert.Same(vm.Commit, host.Hub.Active);
        vm.Commit.Summary = "unfinished";
        int calls = host.Status.Calls;

        vm.Deactivate();
        host.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await Task.Delay(100);

        Assert.Equal(calls, host.Status.Calls);
        Assert.Null(host.Hub.Active);
        Assert.Equal("unfinished", host.State.ViewOf(host.State.CurrentKey).Summary);
    }

    [Fact]
    public async Task Arrow_keys_and_f8_walk_the_files_in_group_order()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Conflicted("c.txt"), ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("u.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        vm.SelectItem(File(vm, "c.txt"), false, false);

        Assert.True(vm.HandleKey(Key.Down, ModifierKeys.None));
        Assert.Equal("s.txt", vm.Selection.Primary!.Path);
        Assert.True(vm.HandleKey(Key.F8, ModifierKeys.None));
        Assert.Equal("u.txt", vm.Selection.Primary!.Path);
        Assert.True(vm.HandleKey(Key.F8, ModifierKeys.Shift));
        Assert.Equal("s.txt", vm.Selection.Primary!.Path);
        Assert.True(vm.HandleKey(Key.Up, ModifierKeys.None));
        Assert.Equal("c.txt", vm.Selection.Primary!.Path);
    }

    [Fact]
    public async Task Escape_and_ctrl_a_change_the_selection_and_unknown_keys_are_left_alone()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        Assert.True(vm.HandleKey(Key.A, ModifierKeys.Control));
        Assert.Equal(2, vm.Selection.Count);
        Assert.True(vm.HandleKey(Key.Escape, ModifierKeys.None));
        Assert.Equal(1, vm.Selection.Count);
        Assert.False(vm.HandleKey(Key.A, ModifierKeys.None));
        Assert.False(vm.HandleKey(Key.Tab, ModifierKeys.None));
    }

    [Fact]
    public async Task Space_toggles_staging_and_enter_opens_a_conflict_or_focuses_the_diff()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Conflicted("c.txt"), ChangesEntries.Unstaged("u.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        int focusRequests = 0;
        vm.DiffFocusRequested += (_, _) => focusRequests++;

        vm.SelectItem(File(vm, "u.txt"), false, false);
        vm.HandleKey(Key.Space, ModifierKeys.None);
        vm.HandleKey(Key.Enter, ModifierKeys.None);
        await WaitUntilAsync(() => host.Staging.Calls.Count == 1);
        Assert.Equal(1, focusRequests);
        Assert.Empty(host.Navigator.Navigations);

        vm.SelectItem(File(vm, "c.txt"), false, false);
        vm.HandleKey(Key.Enter, ModifierKeys.None);
        await WaitUntilAsync(() => host.Navigator.Navigations.Count == 1);
        Assert.Equal(1, focusRequests);
    }

    [Fact]
    public async Task Ctrl_shift_a_is_left_to_the_stage_all_gesture_and_does_not_select_every_file()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        bool handled = vm.HandleKey(Key.A, ModifierKeys.Control | ModifierKeys.Shift);

        Assert.False(handled);
        Assert.Equal(1, vm.Selection.Count);
        Assert.True(vm.HandleKey(Key.A, ModifierKeys.Control));
        Assert.Equal(2, vm.Selection.Count);
    }

    [Fact]
    public async Task Ctrl_enter_is_left_to_the_commit_gesture_instead_of_moving_focus_or_opening_a_conflict()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Conflicted("c.txt"), ChangesEntries.Staged("s.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        int focusRequests = 0;
        vm.DiffFocusRequested += (_, _) => focusRequests++;

        vm.SelectItem(File(vm, "s.txt"), false, false);
        bool onFile = vm.HandleKey(Key.Enter, ModifierKeys.Control);
        vm.SelectItem(File(vm, "c.txt"), false, false);
        bool onConflict = vm.HandleKey(Key.Enter, ModifierKeys.Control);
        bool withAlt = vm.HandleKey(Key.Enter, ModifierKeys.Alt);

        Assert.False(onFile);
        Assert.False(onConflict);
        Assert.False(withAlt);
        Assert.Equal(0, focusRequests);
        Assert.Empty(host.Navigator.Navigations);
        Assert.True(vm.HandleKey(Key.Enter, ModifierKeys.None));
        await WaitUntilAsync(() => host.Navigator.Navigations.Count == 1);
    }

    [Fact]
    public async Task Other_ctrl_chords_do_not_move_or_toggle_the_selection()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        Assert.False(vm.HandleKey(Key.Down, ModifierKeys.Control));
        Assert.False(vm.HandleKey(Key.Space, ModifierKeys.Control));
        Assert.False(vm.HandleKey(Key.Escape, ModifierKeys.Alt));

        Assert.Equal("a.txt", vm.Selection.Primary!.Path);
        Assert.Empty(host.Staging.Calls);
    }

    [Fact]
    public async Task The_palette_amends_through_the_open_page()
    {
        var palette = new ChangesPaletteCommands(host.Workspace, host.Operations, host.Hub);
        PaletteCommand amend = palette.GetCommands().Single(command => command.Id == "changes.amend");
        Assert.Equal("Amend last commit", amend.Title);
        Assert.Null(amend.Gesture);
        Assert.False(amend.IsBisectSafe);
        Assert.False(amend.CheckAvailable());
        Assert.False(amend.Command.CanExecute(null));

        host.Commits.LastMessage = "Earlier summary\n\nEarlier body.";
        host.Status.Status = ChangesEntries.Status("feature/x", ChangesEntries.Unstaged("u.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        Assert.True(amend.CheckAvailable());
        Assert.True(amend.Command.CanExecute(null));
        amend.Command.Execute(null);
        await WaitUntilAsync(() => vm.Commit.IsAmend);

        Assert.Equal("Earlier summary", vm.Commit.Summary);
        Assert.Equal("Earlier body.", vm.Commit.Description);
        Assert.Empty(host.Commits.Requests);
    }

    [Fact]
    public async Task The_page_follows_the_bisect_gate()
    {
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        Assert.True(vm.Gate.IsNormal);

        host.Gate.SetMode(AppMode.Bisect);

        Assert.False(vm.Gate.IsNormal);
        Assert.Equal(AppModeGate.BisectDisabledReason, vm.Gate.DisabledReason);
    }

    [Fact]
    public async Task Group_menus_disable_what_has_nothing_to_act_on()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Staged("s.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        IReadOnlyList<MenuItemModel> staged = vm.BuildGroupMenu(ChangesGroupKind.Staged);
        IReadOnlyList<MenuItemModel> unstaged = vm.BuildGroupMenu(ChangesGroupKind.Unstaged);

        Assert.Equal(["Unstage all", "Stash staged changes"], staged.Select(item => item.Header).ToArray());
        Assert.All(staged, item => Assert.True(item.IsEnabled));
        MenuItemModel[] actions = [.. unstaged.Where(item => !item.IsSeparator)];
        Assert.Equal(["Stage all", "Stash unstaged changes", "Discard all unstaged changes\u2026", "Clean untracked files\u2026"], actions.Select(item => item.Header).ToArray());
        Assert.All(actions, item => Assert.False(item.IsEnabled));
        Assert.All(actions, item => Assert.False(string.IsNullOrEmpty(item.DisabledReason)));
        Assert.Equal("Ctrl+Shift+A", actions[0].ShortcutText);
        Assert.True(actions[2].IsDanger);
        Assert.True(actions[3].IsDanger);
    }

    [Fact]
    public async Task The_clean_item_is_enabled_only_when_untracked_files_exist_and_discard_only_for_tracked_ones()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Untracked("new.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        MenuItemModel[] actions = [.. vm.BuildGroupMenu(ChangesGroupKind.Unstaged).Where(item => !item.IsSeparator)];

        Assert.True(actions[0].IsEnabled);
        Assert.False(actions[2].IsEnabled);
        Assert.True(actions[3].IsEnabled);
    }

    [Fact]
    public async Task The_menu_of_an_unstaged_file_has_the_single_file_actions_and_the_contributions()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("src/a.cs"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        IReadOnlyList<MenuItemModel> menu = vm.BuildFileMenu(File(vm, "src/a.cs"));

        string[] headers = [.. menu.Where(item => !item.IsSeparator).Select(item => item.Header)];
        Assert.Equal(["Stage", "Discard changes\u2026", "Stash this file", "Ignore", "Open", "Reveal in File Explorer", "Copy path", "Contributed"], headers);
        Assert.Equal("Contributed", menu[^1].Header);
        MenuFileContext context = Assert.Single(host.Contributor.Contexts);
        Assert.Equal(["src/a.cs"], context.Paths.ToArray());
        Assert.Equal(MenuFileSourceKind.WorkingTree, context.Source.Kind);
        Assert.True(menu.Single(item => item.Header == "Discard changes\u2026").IsDanger);
    }

    [Fact]
    public async Task The_menu_of_a_staged_file_offers_unstage_and_marks_the_source_as_the_index()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Staged("a.cs"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        IReadOnlyList<MenuItemModel> menu = vm.BuildFileMenu(File(vm, "a.cs"));

        Assert.Contains(menu, item => item.Header == "Unstage");
        Assert.DoesNotContain(menu, item => item.Header == "Discard changes\u2026");
        Assert.Equal(MenuFileSourceKind.Index, host.Contributor.Contexts.Single().Source.Kind);
    }

    [Fact]
    public async Task Only_untracked_files_can_be_ignored_and_the_patterns_follow_the_path()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Untracked("build/out/app.log"), ChangesEntries.Unstaged("tracked.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        MenuItemModel untracked = vm.BuildFileMenu(File(vm, "build/out/app.log")).Single(item => item.Header == "Ignore");
        MenuItemModel tracked = vm.BuildFileMenu(File(vm, "tracked.txt")).Single(item => item.Header == "Ignore");

        Assert.True(untracked.IsEnabled);
        Assert.Equal(["app.log", "*.log", "build/out/"], untracked.Children.Where(child => child.Command is not null).Select(child => child.Header).ToArray());
        Assert.Contains(untracked.Children, child => child.Children.Count == 3);
        Assert.False(tracked.IsEnabled);
    }

    [Fact]
    public async Task Choosing_an_ignore_pattern_writes_it()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Untracked("app.log"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        MenuItemModel ignore = vm.BuildFileMenu(File(vm, "app.log")).Single(item => item.Header == "Ignore");

        await Run(ignore.Children[1].Command!);

        Assert.Equal([$"ignore:{cGitDiff.Core.Staging.StagingIgnoreTarget.GitIgnore}:*.log"], host.Staging.Calls);
    }

    [Fact]
    public async Task The_menu_of_several_selected_files_stages_unstages_stashes_and_copies_them()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        vm.SelectItem(File(vm, ChangesGroupKind.Staged, "s.txt"), false, false);
        vm.SelectItem(File(vm, ChangesGroupKind.Unstaged, "b.txt"), false, true);

        IReadOnlyList<MenuItemModel> menu = vm.BuildFileMenu(File(vm, ChangesGroupKind.Unstaged, "b.txt"));

        string[] headers = [.. menu.Where(item => !item.IsSeparator).Select(item => item.Header)];
        Assert.Equal(["3 files selected", "Stage 2 files", "Unstage 1 file", "Stash 3 selected files", "Copy paths", "Contributed"], headers);
        Assert.True(menu[0].IsHeading);
        await Run(menu.Single(item => item.Header == "Stage 2 files").Command!);
        await Run(menu.Single(item => item.Header == "Stash 3 selected files").Command!);
        await Run(menu.Single(item => item.Header == "Copy paths").Command!);
        Assert.Equal(["a.txt", "b.txt"], host.Staging.Paths[0].ToArray());
        Assert.Equal(3, host.Stash.Pushes[0].Paths.Count);
        Assert.Equal(3, host.Clipboard.Copied.Single().Split(Environment.NewLine).Length);
        Assert.Equal(3, host.Contributor.Contexts.Single().Paths.Count);
    }

    [Fact]
    public async Task Right_clicking_a_file_outside_the_selection_selects_it_first()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        vm.SelectItem(File(vm, "a.txt"), false, false);
        vm.SelectItem(File(vm, "b.txt"), false, true);

        vm.BuildFileMenu(File(vm, "c.txt"));

        Assert.Equal(["c.txt"], vm.Selection.SelectedItems.Select(file => file.Path).ToArray());
    }

    [Fact]
    public async Task The_menu_of_a_conflict_offers_to_resolve_it()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Conflicted("c.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        IReadOnlyList<MenuItemModel> menu = vm.BuildFileMenu(File(vm, "c.txt"));
        await Run(menu.First(item => item.Header == "Resolve\u2026").Command!);

        Assert.Equal(WorkspacePageKeys.Conflict, Assert.Single(host.Navigator.Navigations).Key);
    }

    [Fact]
    public async Task Open_and_reveal_tell_the_user_when_windows_cannot_open_the_file()
    {
        string name = "changes-open-" + Guid.NewGuid().ToString("N");
        string root = Path.Combine(Path.GetTempPath(), name);
        Directory.CreateDirectory(root);

        try
        {
            await System.IO.File.WriteAllTextAsync(Path.Combine(root, "a.unknown"), "x");
            host.Workspace.Focus(FakeWorkspace.MakeRepo(name));
            host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("a.unknown"));
            host.Launcher.Failure = new System.ComponentModel.Win32Exception("No application is associated with the file.");
            ChangesViewModel vm = host.CreateViewModel();
            await vm.ActivateAsync(null, CancellationToken.None);
            IReadOnlyList<MenuItemModel> menu = vm.BuildFileMenu(File(vm, "a.unknown"));

            await Run(menu.Single(item => item.Header == "Open").Command!);
            await Run(menu.Single(item => item.Header == "Reveal in File Explorer").Command!);

            Assert.Equal(2, host.Toasts.Toasts.Count(toast => toast.Kind == cGitDiff.Toasts.ToastKind.Error));
            Assert.Contains(host.Toasts.Toasts, toast => toast.Text.Contains("No application is associated", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Open_and_reveal_are_disabled_for_a_file_that_is_not_on_disk()
    {
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("deleted.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        IReadOnlyList<MenuItemModel> menu = vm.BuildFileMenu(File(vm, "deleted.txt"));

        Assert.False(menu.Single(item => item.Header == "Open").IsEnabled);
        Assert.False(menu.Single(item => item.Header == "Reveal in File Explorer").IsEnabled);
        Assert.True(menu.Single(item => item.Header == "Copy path").IsEnabled);
    }

    [Fact]
    public async Task Palette_commands_declare_their_gestures_once_and_the_commit_follows_the_open_page()
    {
        var palette = new ChangesPaletteCommands(host.Workspace, host.Operations, host.Hub);
        IReadOnlyList<PaletteCommand> commands = palette.GetCommands();
        PaletteCommand commit = commands.Single(command => command.Id == "changes.commit");

        Assert.Equal(commands.Count, commands.Select(command => command.Id).Distinct().Count());
        Assert.Equal(Key.Enter, commit.Gesture!.Key);
        Assert.Equal(ModifierKeys.Control, commit.Gesture.Modifiers);
        Assert.Equal(new KeyGesture(Key.A, ModifierKeys.Control | ModifierKeys.Shift).Modifiers, commands.Single(command => command.Id == "changes.stage-all").Gesture!.Modifiers);
        Assert.Equal(2, commands.Count(command => command.Gesture is not null));
        Assert.All(commands, command => Assert.False(command.IsBisectSafe));
        Assert.False(commit.CheckAvailable());
        Assert.False(commit.Command.CanExecute(null));

        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Staged("s.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        vm.Commit.Summary = "From the palette";

        Assert.True(commit.CheckAvailable());
        Assert.True(commit.Command.CanExecute(null));

        commit.Command.Execute(null);
        await WaitUntilAsync(() => host.Commits.Requests.Count == 1);
        Assert.Equal("From the palette", host.Commits.Requests[0].Message);
    }

    [Fact]
    public async Task The_palette_bulk_commands_run_without_the_page_being_open()
    {
        var palette = new ChangesPaletteCommands(host.Workspace, host.Operations, host.Hub);
        IReadOnlyList<PaletteCommand> commands = palette.GetCommands();

        commands.Single(command => command.Id == "changes.stage-all").Command.Execute(null);
        commands.Single(command => command.Id == "changes.stash-all").Command.Execute(null);
        await WaitUntilAsync(() => host.Staging.Calls.Count == 1 && host.Stash.Pushes.Count == 1);

        Assert.Equal(["stage-all"], host.Staging.Calls);
        Assert.True(commands.Single(command => command.Id == "changes.stage-all").CheckAvailable());
    }

    private static ChangesFileItem File(ChangesViewModel vm, string path)
    {
        return vm.Items.OfType<ChangesFileItem>().First(file => file.Path == path);
    }

    private static ChangesFileItem File(ChangesViewModel vm, ChangesGroupKind group, string path)
    {
        return vm.Items.OfType<ChangesFileItem>().First(file => file.Group == group && file.Path == path);
    }

    private static string[] Describe(ChangesViewModel vm)
    {
        return [.. vm.Items.Select(item => item switch
        {
            ChangesGroupHeaderItem header => header.Caption,
            ChangesFileItem file => file.Path,
            ChangesPlaceholderItem placeholder => placeholder.Text,
            _ => throw new InvalidOperationException("Unexpected row."),
        })];
    }

    private static Task Run(ICommand command)
    {
        command.Execute(null);
        return command is CommunityToolkit.Mvvm.Input.IAsyncRelayCommand async && async.ExecutionTask is { } task ? task : Task.CompletedTask;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow + WaitLimit;

        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition did not become true in time.");
            await Task.Delay(10);
        }
    }
}
