using cGitDiff.Conflict;
using cGitDiff.Core.Conflict;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Settings;
using cGitDiff.Tests.Shell;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Conflict;

public sealed class ConflictViewModelTests : IDisposable
{
    private readonly ConflictTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public async Task Opening_the_page_lists_the_conflicts_and_loads_the_first_with_its_panes()
    {
        host.MergeWithConflicts("a.txt", "b.txt");

        ConflictViewModel model = await host.OpenPageAsync(null);

        Assert.Equal(["a.txt", "b.txt"], model.Files.Select(file => file.Path));
        Assert.Equal("a.txt", model.SelectedFile?.Path);
        Assert.True(model.IsTextEditorVisible);
        Assert.Equal("main\n", model.OursPane.Text);
        Assert.Equal("side\n", model.TheirsPane.Text);
        Assert.Contains("<<<<<<<", model.ResultPane.Text);
        Assert.Equal("conflict 1 of 1", model.ChunkSummary);
        Assert.Equal("0 of 1 chunk resolved", model.StatusText);
        Assert.False(model.CanMarkResolved);
        Assert.NotNull(model.MarkResolvedToolTip);
    }

    [Fact]
    public async Task A_path_in_the_request_selects_that_file()
    {
        host.MergeWithConflicts("a.txt", "b.txt");

        ConflictViewModel model = await host.OpenPageAsync("b.txt");

        Assert.Equal("b.txt", model.SelectedFile?.Path);
    }

    [Theory]
    [InlineData(ConflictResolution.Ours, "main\n")]
    [InlineData(ConflictResolution.Theirs, "side\n")]
    [InlineData(ConflictResolution.OursThenTheirs, "main\nside\n")]
    [InlineData(ConflictResolution.TheirsThenOurs, "side\nmain\n")]
    public async Task Picking_a_chunk_writes_it_into_the_result_and_allows_marking_resolved(ConflictResolution resolution, string expected)
    {
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);

        model.UseChunkCommand.Execute(new ConflictChunkChoice(0, resolution));

        Assert.Equal(expected, model.ResultPane.Text);
        Assert.True(model.CanMarkResolved);
        Assert.Null(model.MarkResolvedToolTip);
        Assert.Equal("1 of 1 chunk resolved", model.StatusText);
    }

    [Fact]
    public async Task Reset_chunk_brings_the_markers_back()
    {
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        model.UseChunkCommand.Execute(new ConflictChunkChoice(0, ConflictResolution.Ours));

        model.ResetChunkCommand.Execute(null);

        Assert.Contains("<<<<<<<", model.ResultPane.Text);
        Assert.False(model.CanMarkResolved);
    }

    [Fact]
    public async Task All_ours_and_all_theirs_resolve_every_chunk_at_once()
    {
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);

        model.AllTheirsCommand.Execute(null);

        Assert.Equal("side\n", model.ResultPane.Text);
        model.AllOursCommand.Execute(null);
        Assert.Equal("main\n", model.ResultPane.Text);
    }

    [Fact]
    public async Task Editing_the_result_by_hand_turns_the_chunk_buttons_off_until_it_is_reset()
    {
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        model.UseChunkCommand.Execute(new ConflictChunkChoice(0, ConflictResolution.Ours));

        model.OnResultEdited("typed by hand\n");
        model.UseChunkCommand.Execute(new ConflictChunkChoice(0, ConflictResolution.Theirs));

        Assert.Equal("typed by hand\n", model.ResultPane.Text);
        Assert.Equal("Result edited by hand", model.StatusText);
        Assert.Equal((ToastKind.Warning, ConflictViewModel.EditedByHandMessage), Assert.Single(host.Toasts.Toasts));
        model.ResetResultCommand.Execute(null);
        Assert.Equal("main\n", model.ResultPane.Text);
    }

    [Fact]
    public async Task Mark_resolved_stays_off_while_a_marker_is_left_in_a_hand_edit()
    {
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        string withMarkers = model.ResultPane.Text.Replace("main", "main edited", StringComparison.Ordinal);

        model.OnResultEdited(withMarkers);
        Assert.False(model.CanMarkResolved);

        model.OnResultEdited("all clean\n");
        Assert.True(model.CanMarkResolved);
    }

    [Fact]
    public async Task Mark_resolved_saves_the_result_stages_the_file_and_shows_the_empty_state_after_the_last()
    {
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        model.UseChunkCommand.Execute(new ConflictChunkChoice(0, ConflictResolution.OursThenTheirs));

        await model.MarkResolvedCommand.ExecuteAsync(null);

        Assert.Equal("main\nside\n", File.ReadAllText(Path.Combine(host.Repo.Path, "a.txt")));
        Assert.Empty(model.Files);
        Assert.True(model.IsEmpty);
        Assert.Equal("M  a.txt", host.Repo.Git("status", "--porcelain"));
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Success);
        Assert.Contains(host.Workspace.Refreshes, flags => flags != 0);
    }

    [Fact]
    public async Task Mark_resolved_moves_on_to_the_next_conflict()
    {
        host.MergeWithConflicts("a.txt", "b.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        model.AllOursCommand.Execute(null);

        await model.MarkResolvedCommand.ExecuteAsync(null);
        await model.PendingLoad;

        Assert.Equal(["b.txt"], model.Files.Select(file => file.Path));
        Assert.Equal("b.txt", model.SelectedFile?.Path);
        Assert.False(model.IsEmpty);
        Assert.Contains("<<<<<<<", model.ResultPane.Text);
    }

    [Fact]
    public async Task Mark_resolved_does_nothing_while_markers_remain()
    {
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);

        await model.MarkResolvedCommand.ExecuteAsync(null);

        Assert.Single(model.Files);
        Assert.Contains("<<<<<<<", File.ReadAllText(Path.Combine(host.Repo.Path, "a.txt")));
    }

    [Fact]
    public async Task Chunk_navigation_stays_inside_the_chunks()
    {
        host.Repo.CommitFile("a.txt", "1\nx\na\nb\nc\nd\ne\nx\n3\n", "base");
        host.Repo.CheckoutNew("side");
        host.Repo.CommitFile("a.txt", "1\nS\na\nb\nc\nd\ne\nS\n3\n", "side");
        host.Repo.Checkout("main");
        host.Repo.CommitFile("a.txt", "1\nM\na\nb\nc\nd\ne\nM\n3\n", "main");
        host.Repo.Merge("side", true);
        ConflictViewModel model = await host.OpenPageAsync(null);

        model.PreviousChunkCommand.Execute(null);
        Assert.Equal(0, model.CurrentChunk);
        model.NextChunkCommand.Execute(null);
        model.NextChunkCommand.Execute(null);

        Assert.Equal(2, model.ChunkCount);
        Assert.Equal(1, model.CurrentChunk);
        Assert.Equal("conflict 2 of 2", model.ChunkSummary);
    }

    [Fact]
    public async Task A_file_one_side_deleted_shows_the_action_panel_and_the_choice_dialog_resolves_it()
    {
        host.Repo.CommitFile("a.txt", "base\n", "base");
        host.Repo.CheckoutNew("side");
        host.Repo.CommitFile("a.txt", "changed\n", "side changes");
        host.Repo.Checkout("main");
        host.Repo.Git("rm", "-q", "a.txt");
        host.Repo.Commit("main deletes");
        host.Repo.Merge("side", true);
        ConflictViewModel model = await host.OpenPageAsync(null);

        Assert.True(model.IsActionPanelVisible);
        Assert.False(model.IsTextEditorVisible);
        Assert.Equal(StatusConflictKind.DeletedByUs, model.Content?.Kind);

        await model.ResolveDeletionCommand.ExecuteAsync(null);

        Assert.Empty(model.Files);
        Assert.True(File.Exists(Path.Combine(host.Repo.Path, "a.txt")));
    }

    [Fact]
    public async Task A_binary_file_offers_only_a_whole_side()
    {
        host.Repo.CommitFile("data.bin", "base\n", "base");
        host.Repo.CheckoutNew("side");
        File.WriteAllBytes(Path.Combine(host.Repo.Path, "data.bin"), [0, 1, 2]);
        host.Repo.Commit("side binary");
        host.Repo.Checkout("main");
        File.WriteAllBytes(Path.Combine(host.Repo.Path, "data.bin"), [0, 9, 9]);
        host.Repo.Commit("main binary");
        host.Repo.Merge("side", true);
        ConflictViewModel model = await host.OpenPageAsync(null);

        Assert.True(model.IsBinary);
        Assert.True(model.IsActionPanelVisible);

        await model.TakeFileCommand.ExecuteAsync(ConflictSide.Theirs);

        Assert.Equal([0, 1, 2], File.ReadAllBytes(Path.Combine(host.Repo.Path, "data.bin")));
        Assert.Empty(model.Files);
    }

    [Fact]
    public async Task A_file_with_broken_markers_shows_why_and_still_offers_a_whole_side()
    {
        host.MergeWithConflicts("a.txt");
        File.WriteAllText(Path.Combine(host.Repo.Path, "a.txt"), "<<<<<<< HEAD\nonly\n");

        ConflictViewModel model = await host.OpenPageAsync(null);

        Assert.True(model.IsActionPanelVisible);
        Assert.Contains("not closed", model.Content?.DocumentError);
    }

    [Fact]
    public async Task The_page_follows_the_bisect_gate()
    {
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);

        host.Gate.SetMode(AppModes.AppMode.Bisect);

        Assert.False(model.Gate.IsNormal);
        Assert.Equal(AppModes.AppModeGate.BisectDisabledReason, model.Gate.DisabledReason);
    }

    [Fact]
    public async Task A_repository_change_that_resolves_the_file_elsewhere_drops_it_from_the_list()
    {
        host.MergeWithConflicts("a.txt", "b.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        host.Repo.Git("checkout", "--ours", "--", "a.txt");
        host.Repo.Git("add", "a.txt");

        host.Workspace.RequestRefresh(cGitDiff.Core.Repo.RepoChangeFlags.Index);
        await cGitDiff.Tests.Pickers.PickerWait.UntilAsync(() => model.Files.Count == 1);
        await model.PendingLoad;

        Assert.Equal("b.txt", model.SelectedFile?.Path);
    }

    [Fact]
    public async Task A_file_that_fails_to_load_clears_the_page_so_the_result_of_the_file_before_is_never_saved_over_it()
    {
        host.MergeWithConflicts("a.txt", "b.txt");
        var service = new ConflictScriptedService(new ConflictService(GitTestContext.Shared.Clients)) { FailPath = "b.txt" };
        ConflictViewModel model = await host.OpenPageAsync(null, service);
        model.AllOursCommand.Execute(null);

        model.SelectedFile = model.Files[1];
        await model.PendingLoad;
        await model.MarkResolvedCommand.ExecuteAsync(null);

        Assert.Null(model.Content);
        Assert.Null(model.Resolution);
        Assert.False(model.CanMarkResolved);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Error && toast.Text == "bad file");
        Assert.Contains("<<<<<<<", File.ReadAllText(Path.Combine(host.Repo.Path, "a.txt")));
        Assert.Contains("<<<<<<<", File.ReadAllText(Path.Combine(host.Repo.Path, "b.txt")));
    }

    [Fact]
    public async Task While_the_next_file_is_still_loading_nothing_of_the_previous_one_can_be_saved()
    {
        host.MergeWithConflicts("a.txt", "b.txt");
        var service = new ConflictScriptedService(new ConflictService(GitTestContext.Shared.Clients)) { HoldPath = "b.txt" };
        ConflictViewModel model = await host.OpenPageAsync(null, service);
        model.AllOursCommand.Execute(null);
        Assert.True(model.CanMarkResolved);

        model.SelectedFile = model.Files[1];
        await model.MarkResolvedCommand.ExecuteAsync(null);

        Assert.True(model.IsLoading);
        Assert.Null(model.Resolution);
        Assert.False(model.CanMarkResolved);
        Assert.Equal("The file is still loading", model.MarkResolvedToolTip);
        Assert.Contains("<<<<<<<", File.ReadAllText(Path.Combine(host.Repo.Path, "a.txt")));
        service.Gate.SetResult();
        await model.PendingLoad;
        Assert.Equal("b.txt", model.Content?.Path);
        Assert.False(model.IsLoading);
    }

    [Fact]
    public async Task A_submodule_conflict_shows_the_action_panel_and_takes_one_side_without_touching_text()
    {
        host.Repo.CommitFile("a.txt", "base\n", "base");
        string baseId = host.Repo.Head.ToString();
        string oursId = host.Repo.CommitFile("o.txt", "o\n", "ours commit").ToString();
        string theirsId = host.Repo.CommitFile("t.txt", "t\n", "theirs commit").ToString();
        host.Repo.Git("reset", "--hard", baseId);
        host.Repo.Git("update-index", "--add", "--cacheinfo", $"160000,{baseId},sub");
        host.Repo.Git("commit", "-m", "base submodule");
        host.Repo.CheckoutNew("side");
        host.Repo.Git("update-index", "--cacheinfo", $"160000,{theirsId},sub");
        host.Repo.Git("commit", "-m", "side moves");
        host.Repo.Checkout("main");
        host.Repo.Git("update-index", "--cacheinfo", $"160000,{oursId},sub");
        host.Repo.Git("commit", "-m", "main moves");
        host.Repo.Merge("side", true);

        ConflictViewModel model = await host.OpenPageAsync(null);

        Assert.True(model.IsActionPanelVisible);
        Assert.False(model.IsTextEditorVisible);
        Assert.True(model.Content?.IsSubmodule);
        Assert.Contains("A submodule", model.Content?.Notice);
        await model.TakeFileCommand.ExecuteAsync(ConflictSide.Ours);
        Assert.Equal($"160000 {oursId} 0\tsub", host.Repo.Git("ls-files", "-s", "sub"));
        Assert.Empty(model.Files);
    }

    [Fact]
    public async Task Mark_resolved_stays_off_while_a_stray_closing_marker_is_left_in_a_hand_edit()
    {
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);

        model.OnResultEdited("kept\ntheirs\n>>>>>>> feature\n");
        Assert.False(model.CanMarkResolved);

        model.OnResultEdited("kept\ntheirs\n");
        Assert.True(model.CanMarkResolved);
    }

    [Theory]
    [InlineData("kdiff3", "kdiff3")]
    [InlineData("  meld  ", "meld")]
    [InlineData("", null)]
    public async Task The_merge_tool_button_hands_git_the_tool_of_the_settings_and_leaves_the_choice_to_git_when_there_is_none(string setting, string? expected)
    {
        host.MergeWithConflicts("a.txt");
        host.Settings.Update<SettingsGit>(settings => settings with { ExternalMergeTool = string.IsNullOrEmpty(setting) ? null : setting });
        var service = new ConflictScriptedService(new ConflictService(GitTestContext.Shared.Clients));
        ConflictViewModel model = await host.OpenPageAsync(null, service);

        await model.OpenMergeToolCommand.ExecuteAsync(null);

        Assert.True(service.LaunchedMergeTool);
        Assert.Equal(expected, service.LastTool?.Trim());
    }

    [Fact]
    public async Task The_header_names_the_file_and_the_files_step_through_with_the_keyboard_commands()
    {
        host.MergeWithConflicts("a.txt", "b.txt", "c.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);

        Assert.Equal("Resolve conflicts", model.PageTitle);
        Assert.Equal("0 of 1 chunk resolved · file 1 of 3", model.HeaderStatus);

        model.PreviousFileCommand.Execute(null);
        Assert.Equal("a.txt", model.SelectedFile?.Path);

        model.NextFileCommand.Execute(null);
        await model.PendingLoad;
        Assert.Equal("b.txt", model.SelectedFile?.Path);
        Assert.EndsWith("file 2 of 3", model.HeaderStatus);

        model.NextFileCommand.Execute(null);
        model.NextFileCommand.Execute(null);
        await model.PendingLoad;
        Assert.Equal("c.txt", model.SelectedFile?.Path);

        model.PreviousFileCommand.Execute(null);
        Assert.Equal("b.txt", model.SelectedFile?.Path);
    }

    [Fact]
    public async Task The_side_panes_tell_the_bar_how_many_lines_each_chunk_has_on_their_side()
    {
        host.Repo.CommitFile("a.txt", "x\n", "base");
        host.Repo.CheckoutNew("side");
        host.Repo.CommitFile("a.txt", "one\ntwo\nthree\n", "side");
        host.Repo.Checkout("main");
        host.Repo.CommitFile("a.txt", "mine\n", "main");
        host.Repo.Merge("side", true);

        ConflictViewModel model = await host.OpenPageAsync(null);

        Assert.Equal([1], model.OursChunkLines);
        Assert.Equal([3], model.TheirsChunkLines);
    }

    [Theory]
    [InlineData(RepoStateKind.Merge, "Commit merge")]
    [InlineData(RepoStateKind.Rebase, "Continue rebase")]
    [InlineData(RepoStateKind.CherryPick, "Continue cherry-pick")]
    [InlineData(RepoStateKind.Revert, "Continue revert")]
    public async Task The_empty_state_offers_to_carry_on_with_the_operation_that_is_stopped(RepoStateKind kind, string label)
    {
        host.Repo.CommitFile("a.txt", "one\n", "first");
        ConflictViewModel model = await host.OpenPageAsync(null);
        Assert.True(model.IsEmpty);
        Assert.Equal("Conflicts", model.PageTitle);
        Assert.False(model.CanContinue);
        Assert.Equal("Nothing left to resolve.", model.EmptyText);

        host.Monitor.Set(ShellSnapshots.InProgress(kind, 1, 2));
        await model.ContinueCommand.ExecuteAsync(null);

        Assert.True(model.CanContinue);
        Assert.Equal(label, model.ContinueLabel);
        Assert.Contains("from the bar above", model.EmptyText);
        Assert.Equal([kind], host.Continuation.Continued);
    }

    [Fact]
    public async Task A_continue_that_stops_again_says_so()
    {
        host.Repo.CommitFile("a.txt", "one\n", "first");
        ConflictViewModel model = await host.OpenPageAsync(null);
        host.Monitor.Set(ShellSnapshots.InProgress(RepoStateKind.Rebase, 1, 2));
        host.Continuation.Outcome = MergeOperationOutcome.Stopped;

        await model.ContinueCommand.ExecuteAsync(null);

        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Warning && toast.Text.Contains("stopped again"));
    }

    [Fact]
    public async Task Loading_another_file_tells_the_bars_and_the_header_about_its_chunks()
    {
        host.MergeWithConflicts("a.txt", "b.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        var changed = new List<string?>();
        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        model.SelectedFile = model.Files[1];
        await model.PendingLoad;

        Assert.Contains(nameof(ConflictViewModel.OursChunkLines), changed);
        Assert.Contains(nameof(ConflictViewModel.TheirsChunkLines), changed);
        Assert.Contains(nameof(ConflictViewModel.HeaderStatus), changed);
        Assert.Contains(nameof(ConflictViewModel.RevealRequest), changed);
        Assert.EndsWith("file 2 of 2", model.HeaderStatus);
    }
}
