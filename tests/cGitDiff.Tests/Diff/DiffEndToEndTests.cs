using cGitDiff.Core.Diff;
using cGitDiff.Diff;

namespace cGitDiff.Tests.Diff;

/// <summary>The view model against a real repository: what a host would do with each staging request is run by the real git.</summary>
public sealed class DiffEndToEndTests : IDisposable
{
    private const string FileName = "f.txt";
    private const int WholeFileLines = 30;
    private const int WholeFileRounds = 250;
    private const int WholeFileWaitMilliseconds = 20;

    private readonly TempRepo repo = TempRepo.Init();
    private readonly DiffViewModelHarness harness;

    public DiffEndToEndTests()
    {
        repo.CommitFile(FileName, Numbered(30, i => $"line {i}"), "base");
        harness = new DiffViewModelHarness(repo);
        harness.ViewModel.IsStagingMode = true;
    }

    public void Dispose()
    {
        harness.Dispose();
        repo.Dispose();
    }

    private static string Numbered(int count, Func<int, string> line)
    {
        return string.Concat(Enumerable.Range(1, count).Select(i => line(i) + "\n"));
    }

    private DiffLocation Location(DiffTarget target)
    {
        return new DiffLocation(harness.Repo, target, FileName, null);
    }

    private void Apply(DiffStagingRequest request)
    {
        string[] options = request.Target == DiffStagingTarget.Index ? ["--cached"] : [];
        string[] reverse = request.ApplyReverse ? ["-R"] : [];
        GitResult result = DiffTestKit.Apply(repo, request.Patch, [.. options, .. reverse]);
        Assert.True(result.ExitCode == 0, result.Stderr);
    }

    private string Index()
    {
        return repo.TryGit("show", ":" + FileName).StdoutText;
    }

    [Fact]
    public async Task Staging_the_second_hunk_from_the_view_puts_only_that_hunk_in_the_index()
    {
        repo.Write(FileName, Numbered(30, i => i is 3 or 28 ? $"CHANGED {i}" : $"line {i}"));
        await harness.ViewModel.LoadAsync(Location(new DiffTarget.WorkingTreeVsIndex()), CancellationToken.None);

        harness.ViewModel.StageHunkCommand.Execute(1);

        Apply(Assert.Single(harness.Requests));
        Assert.Equal(Numbered(30, i => i == 28 ? "CHANGED 28" : $"line {i}"), Index());
    }

    // The unchanged lines are read from the file after the diff arrives; the document is whole once no collapsed region is left.
    private async Task LoadedWholeAsync(DiffTarget target)
    {
        await harness.ViewModel.LoadAsync(Location(target), CancellationToken.None);

        for (int round = 0; round < WholeFileRounds && !IsWholeFileShown(); round++)
        {
            await Task.Delay(WholeFileWaitMilliseconds);
        }

        Assert.True(IsWholeFileShown(), "The whole file was not shown, so the test shows nothing.");
    }

    private bool IsWholeFileShown()
    {
        DiffPaneModel? pane = harness.ViewModel.Document?.Primary;
        return pane is not null && pane.Rows.All(row => row.Kind != DiffRowKind.Gap) && pane.Rows.Count(row => row.Kind == DiffRowKind.Code) >= WholeFileLines;
    }

    [Fact]
    public async Task With_the_whole_file_shown_two_changes_are_still_two_hunks_and_staging_the_first_stages_only_it()
    {
        repo.Write(FileName, Numbered(WholeFileLines, i => i is 3 or 28 ? $"CHANGED {i}" : $"line {i}"));
        await LoadedWholeAsync(new DiffTarget.WorkingTreeVsIndex());

        Assert.True(harness.ViewModel.IsWholeFile);
        Assert.Equal(2, harness.ViewModel.Source!.Hunks.Length);
        Assert.Equal(2, harness.ViewModel.Document!.Primary.Rows.Count(row => row.Kind == DiffRowKind.HunkHeader));

        harness.ViewModel.StageHunkCommand.Execute(0);

        Apply(Assert.Single(harness.Requests));
        Assert.Equal(Numbered(WholeFileLines, i => i == 3 ? "CHANGED 3" : $"line {i}"), Index());
    }

    [Fact]
    public async Task With_the_whole_file_shown_discarding_the_first_hunk_leaves_the_second_one_in_the_file()
    {
        repo.Write(FileName, Numbered(WholeFileLines, i => i is 3 or 28 ? $"CHANGED {i}" : $"line {i}"));
        await LoadedWholeAsync(new DiffTarget.WorkingTreeVsIndex());

        harness.Safety.Answer = true;
        await harness.ViewModel.DiscardHunkCommand.ExecuteAsync(0);

        Apply(Assert.Single(harness.Requests));
        Assert.Equal(Numbered(WholeFileLines, i => i == 28 ? "CHANGED 28" : $"line {i}"), File.ReadAllText(System.IO.Path.Combine(repo.Path, FileName)));
    }

    [Fact]
    public async Task With_the_whole_file_shown_unstaging_the_second_hunk_of_the_staged_view_leaves_the_first_one_staged()
    {
        repo.Write(FileName, Numbered(WholeFileLines, i => i is 3 or 28 ? $"CHANGED {i}" : $"line {i}"));
        repo.Git("add", FileName);
        await LoadedWholeAsync(new DiffTarget.IndexVsHead());

        Assert.True(harness.ViewModel.IsWholeFile);
        Assert.Equal(2, harness.ViewModel.Source!.Hunks.Length);

        harness.ViewModel.UnstageHunkCommand.Execute(1);

        Apply(Assert.Single(harness.Requests));
        Assert.Equal(Numbered(WholeFileLines, i => i == 3 ? "CHANGED 3" : $"line {i}"), Index());
    }

    [Fact]
    public async Task Unstaging_selected_lines_from_the_staged_view_keeps_the_others_staged()
    {
        repo.Write(FileName, "line 1\nline 2\nnew a\nnew b\nnew c\n" + Numbered(28, i => $"line {i + 2}"));
        repo.Git("add", FileName);
        await harness.ViewModel.LoadAsync(Location(new DiffTarget.IndexVsHead()), CancellationToken.None);
        int newA = Array.FindIndex(harness.ViewModel.Source!.Hunks[0].Lines, l => l.Text == "new a");

        harness.ViewModel.SelectLine(0, newA, false);
        harness.ViewModel.UnstageSelectedLinesCommand.Execute(null);

        Apply(Assert.Single(harness.Requests));
        Assert.StartsWith("line 1\nline 2\nnew b\nnew c\n", Index(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_confirmed_discard_from_the_view_reverts_the_hunk_on_disk_and_a_declined_one_does_not()
    {
        string changed = Numbered(30, i => i == 3 ? "CHANGED 3" : $"line {i}");
        repo.Write(FileName, changed);
        await harness.ViewModel.LoadAsync(Location(new DiffTarget.WorkingTreeVsIndex()), CancellationToken.None);

        harness.Safety.Answer = false;
        await harness.ViewModel.DiscardHunkCommand.ExecuteAsync(0);
        Assert.Empty(harness.Requests);
        Assert.Equal(changed, File.ReadAllText(System.IO.Path.Combine(repo.Path, FileName)));

        harness.Safety.Answer = true;
        await harness.ViewModel.DiscardHunkCommand.ExecuteAsync(0);
        Apply(Assert.Single(harness.Requests));
        Assert.Equal(Numbered(30, i => $"line {i}"), File.ReadAllText(System.IO.Path.Combine(repo.Path, FileName)));
    }

    [Fact]
    public async Task Expanding_all_gaps_reads_the_real_file_and_numbers_the_lines_like_git()
    {
        repo.Write(FileName, Numbered(30, i => i is 3 or 28 ? $"CHANGED {i}" : $"line {i}"));
        DiffViewModel vm = harness.ViewModel;
        vm.Mode = DiffViewMode.Inline;
        await vm.LoadAsync(Location(new DiffTarget.WorkingTreeVsIndex()), CancellationToken.None);

        foreach (DiffGap gap in vm.Document!.Gaps.Where(g => g.IsKnown && g.Count > 0))
        {
            await vm.ExpandCommand.ExecuteAsync(new DiffExpandRequest(gap.Index, DiffExpandDirection.All));
        }

        DiffPaneModel pane = vm.Document!.Primary;
        int[] numbers = pane.Rows.Where(r => r.Kind == DiffRowKind.Code && r.NewLineNumber > 0).Select(r => r.NewLineNumber).ToArray();
        Assert.Equal(Enumerable.Range(1, 30).ToArray(), numbers);
        Assert.DoesNotContain(vm.Document.RowItems.Values, item => item is DiffGapRowItem);
        Assert.Equal("line 15", pane.Texts[Array.FindIndex(pane.Rows, r => r.NewLineNumber == 15)]);
    }

    [Fact]
    public async Task The_whitespace_menu_choice_reloads_through_the_real_service()
    {
        repo.Write(FileName, Numbered(30, i => i == 3 ? "  line 3" : $"line {i}"));
        DiffViewModel vm = harness.ViewModel;
        await vm.LoadAsync(Location(new DiffTarget.WorkingTreeVsIndex()), CancellationToken.None);
        Assert.Equal(DiffViewState.Text, vm.State);

        vm.SetWhitespaceCommand.Execute(DiffWhitespaceMode.IgnoreAll);
        await vm.ReloadCommand.ExecuteAsync(null);

        Assert.Equal(DiffViewState.NoChanges, vm.State);
        Assert.Equal("Only whitespace changed", vm.MessageTitle);
    }

    [Fact]
    public async Task A_renamed_and_edited_file_shows_as_a_rename_with_its_old_path()
    {
        repo.Rename(FileName, "moved.txt");
        repo.Write("moved.txt", Numbered(30, i => i == 3 ? "CHANGED 3" : $"line {i}"));
        repo.Git("add", "-A");
        var location = new DiffLocation(harness.Repo, new DiffTarget.IndexVsHead(), "moved.txt", FileName);

        await harness.ViewModel.LoadAsync(location, CancellationToken.None);

        Assert.Equal(DiffFileChangeStatus.Renamed, harness.ViewModel.Source!.Status);
        Assert.Equal(FileName + " → ", harness.ViewModel.RenamedFromText);
        Assert.Equal(1, harness.ViewModel.AddedCount);
    }

    [Fact]
    public async Task An_untracked_file_loads_as_added_and_stages_by_line()
    {
        repo.Write("new.txt", "one\ntwo\nthree\n");
        var location = new DiffLocation(harness.Repo, new DiffTarget.WorkingTreeVsIndex(), "new.txt", null);
        await harness.ViewModel.LoadAsync(location, CancellationToken.None);

        harness.ViewModel.SelectLine(0, 1, false);
        harness.ViewModel.StageSelectedLinesCommand.Execute(null);

        Assert.Equal(DiffFileChangeStatus.Added, harness.ViewModel.Source!.Status);
        Apply(Assert.Single(harness.Requests));
        Assert.Equal("two\n", repo.TryGit("show", ":new.txt").StdoutText);
    }
}
