using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Lfs;
using cGitDiff.Diff;
using cGitDiff.Settings;

namespace cGitDiff.Tests.Diff;

public sealed class DiffViewModelTests : IDisposable
{
    private readonly DiffViewModelHarness harness = new();

    private DiffViewModel Vm => harness.ViewModel;

    public void Dispose()
    {
        harness.Dispose();
    }

    [Fact]
    public void The_mode_and_options_start_from_the_saved_diff_settings()
    {
        harness.Settings.Update<DiffSettings>(s => s with { Mode = DiffViewMode.Inline, ContextLines = 10, Whitespace = DiffWhitespaceMode.IgnoreAll });

        var other = new DiffViewModel(harness.Diffs, harness.Contents, harness.Marks, harness.Settings, harness.Safety, new DiffFileActions(harness.Clipboard, harness.Dialogs, harness.Launcher, harness.Operations, new DiffExternalTool(GitTestContext.Shared.Clients), harness.Settings), harness.Active, []);

        Assert.Equal(DiffViewMode.Inline, other.Mode);
        Assert.Equal(new DiffOptions(10, DiffWhitespaceMode.IgnoreAll), other.Options);
    }

    [Fact]
    public void Header_choices_are_saved_for_every_diff()
    {
        Vm.SetModeCommand.Execute(DiffViewMode.Inline);
        Vm.SetWhitespaceCommand.Execute(DiffWhitespaceMode.IgnoreChanges);
        Vm.SetContextCommand.Execute(25);

        var saved = harness.Settings.Get<DiffSettings>();
        Assert.Equal((DiffViewMode.Inline, DiffWhitespaceMode.IgnoreChanges, 25), (saved.Mode, saved.Whitespace, saved.ContextLines));
        Assert.True(Vm.IsInline);
        Assert.Equal("Ignore whitespace", Vm.WhitespaceLabel);
        Assert.True(Vm.IsWhitespaceIgnored);
        Assert.Equal("Context: 25", Vm.ContextLabel);
    }

    [Fact]
    public void An_attached_view_model_follows_a_settings_change_and_a_detached_one_does_not()
    {
        Vm.AttachToSettings();
        harness.Settings.Update<DiffSettings>(s => s with { Mode = DiffViewMode.Inline });
        Assert.Equal(DiffViewMode.Inline, Vm.Mode);

        Vm.DetachFromSettings();
        harness.Settings.Update<DiffSettings>(s => s with { Mode = DiffViewMode.Split });

        Assert.Equal(DiffViewMode.Inline, Vm.Mode);
    }

    [Fact]
    public void A_source_with_hunks_is_shown_as_text_with_a_document_and_counts()
    {
        Vm.Source = DiffSamples.TwoHunks();

        Assert.Equal(DiffViewState.Text, Vm.State);
        Assert.NotNull(Vm.Document);
        Assert.Equal((2, 2), (Vm.AddedCount, Vm.RemovedCount));
        Assert.Equal(("f.txt", string.Empty, "M"), (Vm.PathName, Vm.PathDirectory, Vm.StatusLetter));
        Assert.True(Vm.HasFile);
    }

    [Theory]
    [InlineData("f.txt", "f", ".txt")]
    [InlineData("src/a.b/File.Test.cs", "File.Test", ".cs")]
    [InlineData("Makefile", "Makefile", "")]
    [InlineData(".gitignore", ".gitignore", "")]
    [InlineData("notes.averylongtail", "notes.averylongtail", "")]
    [InlineData("dir.d/name", "name", "")]
    public void The_file_name_of_the_header_splits_into_a_stem_and_an_extension_that_is_a_short_dotted_tail(string path, string stem, string extension)
    {
        Vm.Source = DiffSamples.TwoHunks() with { Path = path };

        Assert.Equal((stem, extension), (Vm.PathStem, Vm.PathExtension));
        Assert.Equal(Vm.PathName, Vm.PathStem + Vm.PathExtension);
    }

    [Fact]
    public void A_file_without_hunks_says_why_nothing_shows()
    {
        Vm.Source = DiffSamples.Empty() with { OldMode = "100644", NewMode = "100755" };
        Assert.Equal(DiffViewState.NoChanges, Vm.State);
        Assert.Equal("Only the file mode changed", Vm.MessageTitle);

        Vm.Source = DiffSamples.Empty();
        Vm.SetWhitespaceCommand.Execute(DiffWhitespaceMode.IgnoreAll);
        Assert.Equal("Only whitespace changed", Vm.MessageTitle);
    }

    [Fact]
    public void A_binary_file_shows_both_sizes()
    {
        Vm.Source = DiffSamples.Empty() with { IsBinary = true, OldSize = 2048, NewSize = 5 };

        Assert.Equal(DiffViewState.Binary, Vm.State);
        Assert.Equal("Size 2 KB → 5 B", Vm.MessageDetail);
    }

    [Fact]
    public void A_diff_over_the_threshold_waits_behind_load_diff()
    {
        harness.Settings.Update<DiffSettings>(s => s with { LargeThresholdLines = 3 });
        Vm.AttachToSettings();

        Vm.Source = DiffSamples.TwoHunks();

        Assert.Equal(DiffViewState.Gated, Vm.State);
        Assert.True(Vm.ShowLoadDiff);
        Assert.Null(Vm.Document);

        Vm.LoadDiffAnywayCommand.Execute(null);

        Assert.Equal(DiffViewState.Text, Vm.State);
        Assert.NotNull(Vm.Document);
    }

    [Fact]
    public void Banners_name_eol_only_mode_and_invalid_encoding_changes()
    {
        Vm.Source = DiffSamples.TwoHunks() with { IsEolOnly = true, OldMode = "100644", NewMode = "100755", HasInvalidEncoding = true };

        Assert.Contains(Vm.Banners, b => b.Contains("line endings", StringComparison.Ordinal));
        Assert.Contains(Vm.Banners, b => b.Contains("100644", StringComparison.Ordinal));
        Assert.Contains(Vm.Banners, b => b.Contains("not valid UTF-8", StringComparison.Ordinal));
    }

    [Fact]
    public void An_lfs_file_gets_a_badge_and_a_lock_owner_from_the_provider()
    {
        harness.Marks.Mark = new LfsMark(true, "alice", false);

        Vm.IsReadOnly = true;
        TestAsync.Run(harness.LoadAsync(harness.Unstaged));

        Assert.True(Vm.IsLfsFile);
        Assert.True(Vm.HasLfsLock);
        Assert.False(Vm.IsLfsLockMine);
        Assert.Equal("Locked by alice", Vm.LfsLockToolTip);
    }

    [Fact]
    public async Task Loading_a_location_asks_the_service_with_the_current_options_and_derives_the_side()
    {
        await harness.LoadAsync(harness.Unstaged);

        Assert.Equal(harness.Unstaged, Vm.Location);
        Assert.Equal(DiffStagingSide.Unstaged, Vm.StagingSide);
        Assert.Equal(DiffViewState.Text, Vm.State);
        (DiffTarget target, string path, _, DiffOptions options) = Assert.Single(harness.Diffs.Requests);
        Assert.IsType<DiffTarget.WorkingTreeVsIndex>(target);
        Assert.Equal(("f.txt", DiffOptions.Standard), (path, options));

        await harness.LoadAsync(harness.Staged);
        Assert.Equal(DiffStagingSide.Staged, Vm.StagingSide);
    }

    [Fact]
    public async Task The_old_path_of_a_rename_reaches_the_service()
    {
        var location = new DiffLocation(harness.Repo, new DiffTarget.IndexVsHead(), "new.txt", "old.txt");

        await Vm.LoadAsync(location, CancellationToken.None);

        Assert.Equal("old.txt", Assert.Single(harness.Diffs.Requests).OldPath);
    }

    [Fact]
    public async Task Changing_whitespace_or_context_reloads_the_same_file_with_the_new_options()
    {
        await harness.LoadAsync(harness.Unstaged);

        Vm.SetWhitespaceCommand.Execute(DiffWhitespaceMode.IgnoreAll);
        Vm.SetContextCommand.Execute(DiffOptions.FullFileContext);

        Assert.Equal(3, harness.Diffs.Requests.Count);
        Assert.Equal(new DiffOptions(DiffOptions.FullFileContext, DiffWhitespaceMode.IgnoreAll), harness.Diffs.Requests[^1].Options);
    }

    [Fact]
    public void Without_a_location_the_options_have_nothing_to_reload()
    {
        Vm.Source = DiffSamples.TwoHunks();

        Vm.SetWhitespaceCommand.Execute(DiffWhitespaceMode.IgnoreAll);

        Assert.Empty(harness.Diffs.Requests);
        Assert.False(Vm.CanReload);
    }

    [Fact]
    public async Task A_newer_load_supersedes_one_still_running()
    {
        var firstGate = new TaskCompletionSource<DiffFile>();
        int calls = 0;
        harness.Diffs.Responder = (_, token) => ++calls == 1 ? firstGate.Task.WaitAsync(token) : Task.FromResult(DiffSamples.TwoHunks() with { OldPath = "second" });
        harness.Contents.Sides[DiffSide.New] = DiffSamples.NewSideContent();

        Task first = Vm.LoadAsync(harness.Unstaged, CancellationToken.None);
        Task second = Vm.LoadAsync(harness.Staged, CancellationToken.None);
        await second;
        firstGate.SetResult(DiffSamples.TwoHunks() with { OldPath = "first" });
        await first;

        Assert.Equal("second", Vm.Source?.OldPath);
        Assert.Equal(harness.Staged, Vm.Location);
        Assert.False(Vm.IsLoading);
    }

    [Fact]
    public async Task A_failed_load_shows_the_git_message_instead_of_throwing()
    {
        harness.Diffs.Responder = (_, _) => Task.FromException<DiffFile>(new cGitDiff.Core.Git.GitError(["diff"], 128, "fatal: bad revision 'x'"));

        await Vm.LoadAsync(harness.Unstaged, CancellationToken.None);

        Assert.Equal(DiffViewState.Failed, Vm.State);
        Assert.Equal("bad revision 'x'", Vm.ErrorMessage);
        Assert.Equal("bad revision 'x'", Vm.MessageDetail);
    }

    [Fact]
    public async Task Clear_empties_the_view_and_forgets_the_location()
    {
        await harness.LoadAsync(harness.Unstaged);

        Vm.Clear();

        Assert.Null(Vm.Source);
        Assert.Null(Vm.Location);
        Assert.Equal(DiffViewState.Empty, Vm.State);
        Assert.Null(Vm.Document);
    }

    [Fact]
    public async Task Without_services_loading_is_refused_loudly()
    {
        var bare = new DiffViewModel();

        await Assert.ThrowsAsync<InvalidOperationException>(() => bare.LoadAsync(harness.Unstaged, CancellationToken.None));
    }

    [Fact]
    public void The_view_model_without_services_still_shows_a_source()
    {
        var bare = new DiffViewModel { Source = DiffSamples.TwoHunks() };

        Assert.Equal(DiffViewState.Text, bare.State);
        Assert.NotNull(bare.Document);
    }

    [Fact]
    public void Next_and_previous_change_raise_a_navigation_request()
    {
        var seen = new List<DiffNavigationDirection>();
        Vm.NavigationRequested += (_, direction) => seen.Add(direction);

        Vm.NextChangeCommand.Execute(null);
        Vm.PreviousChangeCommand.Execute(null);

        Assert.Equal([DiffNavigationDirection.Next, DiffNavigationDirection.Previous], seen);
    }

    [Fact]
    public async Task The_more_menu_lists_the_diff_actions_and_what_contributors_add()
    {
        await harness.LoadAsync(harness.Unstaged);

        var headers = Vm.BuildMoreMenu().Where(i => !i.IsSeparator).Select(i => i.Header).ToList();

        Assert.Equal(["Open file", "Open in external diff tool", "Copy patch", "Save patch…", "Copy path", "Word-level highlights", "Syntax highlighting"], headers);
    }

    [Fact]
    public async Task Open_file_copy_patch_and_save_patch_do_their_default_when_the_host_does_not_handle_them()
    {
        await harness.LoadAsync(harness.Unstaged);
        string saved = System.IO.Path.Combine(harness.Folder, "out.patch");
        harness.Dialogs.SaveAs = saved;

        Vm.OpenFileCommand.Execute(null);
        Vm.CopyPatchCommand.Execute(null);
        await Vm.SavePatchCommand.ExecuteAsync(null);

        Assert.EndsWith("f.txt", Assert.Single(harness.Launcher.Opened), StringComparison.Ordinal);
        Assert.StartsWith("diff --git a/f.txt b/f.txt", Assert.Single(harness.Clipboard.Copied), StringComparison.Ordinal);
        Assert.Equal(harness.Clipboard.Copied[0], await File.ReadAllTextAsync(saved, Encoding.UTF8));
    }

    [Fact]
    public async Task A_host_that_handles_the_requests_gets_them_instead_of_the_default()
    {
        await harness.LoadAsync(harness.Unstaged);
        var opened = new List<DiffFileRequest>();
        var copied = new List<DiffPatchRequest>();
        Vm.OpenFileRequested += (_, request) => opened.Add(request);
        Vm.CopyPatchRequested += (_, request) => copied.Add(request);

        Vm.OpenFileCommand.Execute(null);
        Vm.CopyPatchCommand.Execute(null);

        Assert.Equal("f.txt", Assert.Single(opened).Path);
        Assert.Equal("f.txt", Assert.Single(copied).Path);
        Assert.Empty(harness.Launcher.Opened);
        Assert.Empty(harness.Clipboard.Copied);
    }

    [Fact]
    public async Task The_external_tool_runs_through_the_operation_runner()
    {
        await harness.LoadAsync(harness.Unstaged);

        await Vm.OpenExternalToolCommand.ExecuteAsync(null);

        Assert.Equal("Open in external diff tool", Assert.Single(harness.Operations.Labels));
    }

    [Fact]
    public void The_whitespace_and_context_menus_check_the_current_choice()
    {
        Vm.SetWhitespaceCommand.Execute(DiffWhitespaceMode.IgnoreChanges);
        Vm.SetContextCommand.Execute(10);

        Assert.Equal("Ignore changes in amount of whitespace", Assert.Single(Vm.BuildWhitespaceMenu(), i => i.IsChecked).Header);
        Assert.Equal("10 lines", Assert.Single(Vm.BuildContextMenu(), i => i.IsChecked).Header);
        Assert.Equal(4, Vm.BuildContextMenu().Count);
    }

    [Fact]
    public void The_palette_tracker_follows_the_view_that_loaded_last()
    {
        var other = new DiffViewModel();

        Vm.OnViewLoaded();
        Assert.Same(Vm, harness.Active.Current);

        harness.Active.Activate(other);
        harness.Active.Deactivate(Vm);
        Assert.Same(other, harness.Active.Current);

        harness.Active.Deactivate(other);
        Assert.Null(harness.Active.Current);
    }
}
