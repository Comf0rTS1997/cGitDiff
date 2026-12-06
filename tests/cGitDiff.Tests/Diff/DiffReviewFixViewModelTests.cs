using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Menus;
using cGitDiff.Settings;
using ICSharpCode.AvalonEdit.Document;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the code-review findings in the diff view model, on fakes of its services.</summary>
public sealed class DiffReviewFixViewModelTests : IDisposable
{
    private readonly DiffViewModelHarness harness = new();

    private DiffViewModel Vm => harness.ViewModel;

    public void Dispose()
    {
        harness.Dispose();
    }

    private async Task LoadStagingAsync(DiffLocation location)
    {
        Vm.IsStagingMode = true;
        await harness.LoadAsync(location);
    }

    private static DiffFile DifferentContent()
    {
        return DiffSamples.TwoHunks() with { Hunks = DiffSamples.TwoHunks().Hunks[..1] };
    }

    [Fact]
    public async Task A_discard_confirmed_after_the_diff_reloaded_with_other_content_applies_nothing()
    {
        await LoadStagingAsync(harness.Unstaged);
        harness.Safety.OnAsked = () =>
        {
            harness.Diffs.Response = DifferentContent();
            TestAsync.Run(Vm.LoadAsync(harness.Unstaged, CancellationToken.None));
        };

        await Vm.DiscardHunkCommand.ExecuteAsync(1);

        Assert.Empty(harness.Requests);
        Assert.Single(Vm.Source!.Hunks);
    }

    [Fact]
    public async Task A_discard_of_lines_confirmed_after_the_diff_reloaded_with_other_content_applies_nothing()
    {
        await LoadStagingAsync(harness.Unstaged);
        Vm.SelectLine(1, 2, false);
        harness.Safety.OnAsked = () =>
        {
            harness.Diffs.Response = DifferentContent();
            TestAsync.Run(Vm.LoadAsync(harness.Unstaged, CancellationToken.None));
        };

        await Vm.DiscardSelectedLinesCommand.ExecuteAsync(null);

        Assert.Empty(harness.Requests);
    }

    [Fact]
    public async Task A_discard_still_applies_when_the_view_was_cleared_and_reloaded_with_the_same_hunk_during_the_dialog()
    {
        await LoadStagingAsync(harness.Unstaged);
        Vm.SelectLine(1, 2, false);
        harness.Safety.OnAsked = () =>
        {
            Vm.Clear();
            Vm.IsStagingMode = true;
            harness.Diffs.Response = DiffSamples.TwoHunks();
            TestAsync.Run(Vm.LoadAsync(harness.Unstaged, CancellationToken.None));
        };

        await Vm.DiscardHunkCommand.ExecuteAsync(1);
        Vm.SelectLine(1, 2, false);
        await Vm.DiscardSelectedLinesCommand.ExecuteAsync(null);

        Assert.Equal([DiffStagingScope.Hunk, DiffStagingScope.Lines], harness.Requests.Select(r => r.Scope));
    }

    [Fact]
    public async Task A_refresh_that_brings_the_same_diff_does_not_cancel_a_discard_in_progress()
    {
        await LoadStagingAsync(harness.Unstaged);
        harness.Safety.OnAsked = () =>
        {
            harness.Diffs.Response = DiffSamples.TwoHunks();
            TestAsync.Run(Vm.LoadAsync(harness.Unstaged, CancellationToken.None));
        };

        await Vm.DiscardHunkCommand.ExecuteAsync(0);

        Assert.Single(harness.Requests);
    }

    [Fact]
    public async Task A_reload_with_the_same_content_keeps_the_shown_source_the_selection_and_the_opened_lines()
    {
        await LoadStagingAsync(harness.Unstaged);
        Vm.SelectLine(0, 1, false);
        await Vm.ExpandCommand.ExecuteAsync(new DiffExpandRequest(1, DiffExpandDirection.Down));
        DiffFile shown = Vm.Source!;
        DiffDocumentModel document = Vm.Document!;
        harness.Diffs.Response = DiffSamples.TwoHunks();

        await Vm.LoadAsync(harness.Unstaged, CancellationToken.None);

        Assert.Same(shown, Vm.Source);
        Assert.Same(document, Vm.Document);
        Assert.True(Vm.HasSelection);
    }

    [Fact]
    public async Task A_reload_with_changed_content_replaces_the_source_and_clears_the_selection()
    {
        await LoadStagingAsync(harness.Unstaged);
        Vm.SelectLine(0, 1, false);
        harness.Diffs.Response = DifferentContent();

        await Vm.LoadAsync(harness.Unstaged, CancellationToken.None);

        Assert.Single(Vm.Source!.Hunks);
        Assert.False(Vm.HasSelection);
    }

    [Fact]
    public void Content_comparison_sees_a_changed_line_a_changed_header_and_equal_copies()
    {
        DiffFile first = DiffSamples.TwoHunks();
        DiffFile copy = DiffSamples.TwoHunks();
        DiffHunk[] hunks = [.. copy.Hunks];
        hunks[1] = hunks[1] with { Lines = [.. hunks[1].Lines.Take(2), new DiffLine(DiffLineKind.Added, 0, 40, "other"), .. hunks[1].Lines.Skip(3)] };

        Assert.True(DiffContentComparison.HaveSameContent(first, copy));
        Assert.False(DiffContentComparison.HaveSameContent(first, copy with { Hunks = hunks }));
        Assert.False(DiffContentComparison.HaveSameContent(first, copy with { OldMode = "100755" }));
    }

    [Fact]
    public async Task While_whitespace_is_ignored_stage_is_not_offered_but_unstage_and_discard_stay()
    {
        harness.ViewModel.SetWhitespaceCommand.Execute(DiffWhitespaceMode.IgnoreAll);
        await LoadStagingAsync(harness.Unstaged);

        var item = Assert.IsType<DiffHunkRowItem>(Vm.Document!.RowItems[0]);
        Vm.StageHunkCommand.Execute(0);
        Vm.SelectLine(0, 2, false);
        Vm.StageSelectedLinesCommand.Execute(null);

        Assert.Equal((false, true), (item.ShowStage, item.ShowDiscard));
        Assert.Empty(harness.Requests);
        Assert.False(Vm.CanStageSelection);
        Assert.True(Vm.CanDiscardSelection);
        Assert.Contains(Vm.Banners, banner => banner.Contains("whitespace is ignored", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Showing_whitespace_again_offers_stage_even_when_the_reloaded_diff_has_the_same_content()
    {
        harness.ViewModel.SetWhitespaceCommand.Execute(DiffWhitespaceMode.IgnoreAll);
        await LoadStagingAsync(harness.Unstaged);
        Assert.False(Vm.CanStageFromSource);

        harness.ViewModel.SetWhitespaceCommand.Execute(DiffWhitespaceMode.Show);
        await Vm.LoadAsync(harness.Unstaged, CancellationToken.None);

        Assert.True(Vm.CanStageFromSource);
        Assert.True(Assert.IsType<DiffHunkRowItem>(Vm.Document!.RowItems[0]).ShowStage);
    }

    [Fact]
    public async Task A_stale_diff_that_ignored_whitespace_still_blocks_stage_after_the_option_is_switched_back()
    {
        harness.ViewModel.SetWhitespaceCommand.Execute(DiffWhitespaceMode.IgnoreAll);
        await LoadStagingAsync(harness.Unstaged);
        var gate = new TaskCompletionSource<DiffFile>();
        harness.Diffs.Responder = (_, _) => gate.Task;

        Vm.SetWhitespaceCommand.Execute(DiffWhitespaceMode.Show);
        Vm.StageHunkCommand.Execute(0);

        Assert.Empty(harness.Requests);
        gate.SetResult(DiffSamples.TwoHunks());
        harness.Diffs.Responder = null;
    }

    [Fact]
    public async Task Hunk_and_line_staging_is_not_offered_for_lfs_content_submodules_or_type_changes()
    {
        DiffFile[] unstageable =
        [
            DiffSamples.TwoHunks() with { IsLfsPointer = true },
            DiffSamples.TwoHunks() with { OldMode = "160000", NewMode = "160000" },
            DiffSamples.TwoHunks() with { Status = DiffFileChangeStatus.TypeChanged },
        ];

        foreach (DiffFile file in unstageable)
        {
            harness.Diffs.Response = file;
            await LoadStagingAsync(harness.Unstaged);

            Assert.False(Vm.CanStageSource);
            Vm.StageHunkCommand.Execute(0);
        }

        Assert.Empty(harness.Requests);
    }

    [Fact]
    public async Task Raising_the_large_diff_threshold_lifts_the_gate_and_lowering_it_sets_it_again()
    {
        harness.Settings.Update<DiffSettings>(s => s with { LargeThresholdLines = 3 });
        Vm.AttachToSettings();
        await harness.LoadAsync(harness.Unstaged);
        Assert.Equal(DiffViewState.Gated, Vm.State);

        harness.Settings.Update<DiffSettings>(s => s with { LargeThresholdLines = 10_000 });
        Assert.Equal(DiffViewState.Text, Vm.State);
        Assert.NotNull(Vm.Document);

        harness.Settings.Update<DiffSettings>(s => s with { LargeThresholdLines = 3 });
        Assert.Equal(DiffViewState.Gated, Vm.State);
        Vm.DetachFromSettings();
    }

    [Fact]
    public async Task Expanding_and_switching_file_before_the_read_ends_does_not_throw()
    {
        var gate = new TaskCompletionSource<byte[]>();
        harness.Contents.Responder = (_, _, token) => gate.Task.WaitAsync(token);
        await Vm.LoadAsync(harness.Unstaged, CancellationToken.None);
        Task expand = Vm.ExpandCommand.ExecuteAsync(new DiffExpandRequest(1, DiffExpandDirection.All));
        harness.Diffs.Response = DiffSamples.Empty() with { Path = "other.txt" };

        await Vm.LoadAsync(harness.Unstaged with { Path = "other.txt" }, CancellationToken.None);
        await expand;

        Assert.Equal("other.txt", Vm.Source!.Path);
    }

    [Fact]
    public async Task A_deleted_file_after_a_modified_one_has_no_leftover_collapsed_row_from_the_old_file()
    {
        harness.Settings.Update<DiffSettings>(current => current with { CollapseUnchanged = true });
        Vm.AttachToSettings();
        await harness.LoadAsync(harness.Unstaged);
        await WaitForAsync(() => Vm.Document!.RowItems.Values.Any(item => item is DiffGapRowItem { Caption: "9 unchanged lines" }));
        DiffFile deleted = DiffSamples.TwoHunks() with { Status = DiffFileChangeStatus.Deleted, NewMode = null };
        harness.Diffs.Response = deleted;

        await Vm.LoadAsync(harness.Unstaged, CancellationToken.None);

        Assert.DoesNotContain(Vm.Document!.RowItems.Values, item => item is DiffGapRowItem { Caption: "9 unchanged lines" });
        Assert.All(Vm.Document.Gaps, gap => Assert.False(gap.Index == Vm.Document.Gaps.Length - 1 && gap.IsKnown));
    }

    [Fact]
    public async Task The_previous_files_pictures_are_gone_when_the_next_image_fails_to_load()
    {
        byte[] png = Png();
        harness.Contents.Responder = (_, path, _) => path == "a.png" ? Task.FromResult(png) : Task.FromException<byte[]>(new IOException("gone"));
        harness.Diffs.Response = DiffSamples.Empty() with { Path = "a.png", IsBinary = true, Status = DiffFileChangeStatus.Added, NewSize = 70 };
        await Vm.LoadAsync(harness.Unstaged with { Path = "a.png" }, CancellationToken.None);
        await WaitForAsync(() => Vm.NewImage is not null);
        harness.Diffs.Response = DiffSamples.Empty() with { Path = "b.png", IsBinary = true, Status = DiffFileChangeStatus.Added, NewSize = 70 };

        await Vm.LoadAsync(harness.Unstaged with { Path = "b.png" }, CancellationToken.None);
        await WaitForAsync(() => Vm.ImageError is not null);

        Assert.Null(Vm.NewImage);
        Assert.Null(Vm.OldImage);
        Assert.Equal("gone", Vm.ImageError);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (int i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(20);
        }

        Assert.True(condition(), "The view model did not reach the expected state in time.");
    }

    [Fact]
    public async Task An_image_over_the_size_limit_is_shown_as_a_binary_file_with_its_sizes()
    {
        harness.Diffs.Response = DiffSamples.Empty() with { Path = "huge.png", IsBinary = true, OldSize = 40L * 1024 * 1024, NewSize = 41L * 1024 * 1024 };

        await Vm.LoadAsync(harness.Unstaged with { Path = "huge.png" }, CancellationToken.None);

        Assert.Equal(DiffViewState.Binary, Vm.State);
        Assert.Equal(0, harness.Contents.Reads);
    }

    [Fact]
    public void A_carriage_return_inside_a_line_cannot_split_it_in_the_editor_document()
    {
        string text = DiffTestKit.Join(
            "diff --git a/c.txt b/c.txt",
            "index 1..2 100644",
            "--- a/c.txt",
            "+++ b/c.txt",
            "@@ -1,3 +1,3 @@",
            " first",
            "-mid\rdle",
            "+mid\rdle" + (char)0x2028 + "changed",
            " last");
        DiffFile file = DiffGitParser.Parse(System.Text.Encoding.UTF8.GetBytes(text)).Single();

        foreach (DiffViewMode mode in new[] { DiffViewMode.Inline, DiffViewMode.Split })
        {
            DiffDocumentModel model = DiffDocumentBuilder.Build(new DiffDocumentInputs(file, mode, DiffExpansion.Empty, null, null, false, new DiffRowActions(false, false, false, Vm.NextChangeCommand, Vm.NextChangeCommand, Vm.NextChangeCommand, Vm.NextChangeCommand)));

            Assert.Equal(model.RowCount, new TextDocument(model.Primary.Text).LineCount);
            Assert.Equal(model.RowCount, new TextDocument(model.Secondary?.Text ?? model.Primary.Text).LineCount);
        }
    }

    [Fact]
    public void Lines_revealed_by_expanding_get_the_same_protection_and_utf16_files_decode()
    {
        string[] lines = DiffContentLines.Split(System.Text.Encoding.UTF8.GetBytes("a\rb\nc\n"));
        string[] utf16 = DiffContentLines.Split([.. System.Text.Encoding.Unicode.GetPreamble(), .. System.Text.Encoding.Unicode.GetBytes("héllo\nsecond\n")]);
        string[] utf16WithoutMark = DiffContentLines.Split(System.Text.Encoding.Unicode.GetBytes("héllo\nsecond\n"));

        Assert.Equal(2, lines.Length);
        Assert.Equal(lines.Length, new TextDocument(string.Join('\n', lines)).LineCount);
        Assert.Equal(["héllo", "second"], utf16);
        Assert.Equal(["héllo", "second"], utf16WithoutMark);
    }

    [Fact]
    public async Task A_stash_diff_hands_the_contributors_the_commit_of_the_stash_and_never_the_working_copy()
    {
        var recorded = new List<MenuFileSource>();
        var contributor = new RecordingContributor(recorded);
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "1\n", "base");
        repo.Write("a.txt", "stashed\n");
        repo.Stash("work");
        using var real = new DiffViewModelHarness(repo, [contributor]);
        var location = new DiffLocation(real.Repo, new DiffTarget.StashChanges(0), "a.txt", null);

        await real.ViewModel.LoadAsync(location, CancellationToken.None);
        real.ViewModel.BuildMoreMenu();

        MenuFileSource source = Assert.Single(recorded);
        Assert.Equal(MenuFileSourceKind.Commit, source.Kind);
        Assert.Equal(repo.Git("rev-parse", "stash@{0}"), source.CommitId.ToString());
    }

    [Fact]
    public async Task A_range_diff_hands_the_contributors_the_commit_the_range_ends_at()
    {
        var recorded = new List<MenuFileSource>();
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "1\n", "base");
        repo.CheckoutNew("side");
        repo.CommitFile("a.txt", "2\n", "side");
        using var real = new DiffViewModelHarness(repo, [new RecordingContributor(recorded)]);
        var location = new DiffLocation(real.Repo, new DiffTarget.CommitRange("main", "side", true), "a.txt", null);

        await real.ViewModel.LoadAsync(location, CancellationToken.None);
        real.ViewModel.BuildMoreMenu();

        Assert.Equal(repo.Git("rev-parse", "side"), Assert.Single(recorded).CommitId.ToString());
    }

    private static byte[] Png()
    {
        BitmapSource source = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 255, 255 }, 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private sealed class RecordingContributor : IMenuFileContributor
    {
        private readonly List<MenuFileSource> recorded;

        public RecordingContributor(List<MenuFileSource> recorded)
        {
            this.recorded = recorded;
        }

        public IReadOnlyList<MenuItemModel> GetItems(MenuFileContext context)
        {
            recorded.Add(context.Source);
            return [];
        }
    }
}
