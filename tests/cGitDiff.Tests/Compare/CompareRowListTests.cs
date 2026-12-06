using System.Collections.ObjectModel;
using System.Collections.Specialized;
using cGitDiff.Compare;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Diff;
using cGitDiff.Core.History;
using cGitDiff.Diff;
using cGitDiff.FileTree;
using cGitDiff.Tests.Blame;

namespace cGitDiff.Tests.Compare;

/// <summary>The single list of the Compare window: three groups behind their headers, and how a streamed commit finds its place.</summary>
public sealed class CompareRowListTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameAppHost host;

    public CompareRowListTests()
    {
        host = new BlameAppHost(repo);
    }

    public void Dispose()
    {
        host.Dispose();
        repo.Dispose();
    }

    private static CompareCommitRow CommitRow(char digit)
    {
        var header = new HistoryCommitHeader(GitObjectId.Parse(new string(digit, 40)), [], "A", "a@e.com", "A", "a@e.com", 1, 1, "subject " + digit);
        return new CompareCommitRow(header, DateTimeOffset.UnixEpoch);
    }

    private static string NameOf(object row)
    {
        return row is CompareGroupHeaderRow header ? header.Text : row.GetType().Name;
    }

    private static CompareFileRow FileRow(string path)
    {
        return new CompareFileRow(new CompareFile(new DiffFileChange(path, null, DiffFileChangeStatus.Modified, false, null, null, 1, 0), false));
    }

    // main: base - onMain; feature: base - featureOne - featureTwo
    private async Task<CompareViewModel> OpenAsync(CompareSpec spec)
    {
        repo.CommitFile("shared.txt", "base", "base");
        repo.CheckoutNew("feature");
        repo.CommitFile("feature.txt", "f1", "feature one");
        repo.CommitFile("feature.txt", "f1 and more", "feature two");
        repo.Checkout("main");
        repo.CommitFile("main.txt", "m", "on main");
        await host.FocusAsync();
        CompareViewModel window = host.CreateCompare();
        await window.StartAsync(host.Context, spec);
        await window.LastDiffLoad;
        await BlameAppHost.SettleAsync(window.Diff);
        return window;
    }

    [Fact]
    public async Task The_window_lists_only_in_b_then_only_in_a_then_the_files_each_behind_its_header()
    {
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));

        string[] shown = [.. window.Rows.Cast<object>().Select(NameOf)];

        Assert.Equal(
            ["Only in feature (2)", nameof(CompareCommitRow), nameof(CompareCommitRow), "Only in main (1)", nameof(CompareCommitRow), "Files changed (1)", nameof(FileTreeFolderRow), nameof(CompareFileRow)],
            shown);
        Assert.Equal(8, window.Rows.Count);
    }

    [Fact]
    public async Task A_comparison_with_the_files_on_disk_has_only_the_files_group()
    {
        repo.CommitFile("keep.txt", "k", "base");
        repo.Write("keep.txt", "changed");
        await host.FocusAsync();
        CompareViewModel window = host.CreateCompare();
        await window.StartAsync(host.Context, new CompareSpec("HEAD", null, false));
        await window.LastDiffLoad;
        await BlameAppHost.SettleAsync(window.Diff);

        string[] shown = [.. window.Rows.Cast<object>().Select(NameOf)];

        Assert.Equal(["Files changed (1)", nameof(FileTreeFolderRow), nameof(CompareFileRow)], shown);
        Assert.Equal("1 file differ", window.FilesDifferText);
    }

    [Fact]
    public void Nothing_is_listed_before_a_comparison_was_read_and_the_headers_are_never_selectable()
    {
        var right = new ObservableCollection<CompareCommitRow>();
        var left = new ObservableCollection<CompareCommitRow>();
        var rows = new CompareRowList(right, left);

        Assert.Empty(rows);
        rows.Show(true);

        Assert.Equal(3, rows.Count);
        Assert.All(rows.Cast<CompareRow>(), row => Assert.True(row.IsGroupHeader));
        Assert.True(rows.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => rows.Add(CommitRow('1')));
    }

    [Fact]
    public void A_streamed_commit_is_announced_at_its_own_place_in_the_one_list()
    {
        var right = new ObservableCollection<CompareCommitRow>();
        var left = new ObservableCollection<CompareCommitRow>();
        var rows = new CompareRowList(right, left);
        rows.SetFiles([FileRow("a.txt"), FileRow("b.txt")]);
        rows.Show(true);
        var announced = new List<(NotifyCollectionChangedAction Action, int Index)>();
        rows.CollectionChanged += (_, e) => announced.Add((e.Action, e.NewStartingIndex));

        right.Add(CommitRow('1'));
        left.Add(CommitRow('2'));
        right.Add(CommitRow('3'));

        // Rows: header, 1, 3, header, 2, header, a, b.
        Assert.Equal([(NotifyCollectionChangedAction.Add, 1), (NotifyCollectionChangedAction.Add, 3), (NotifyCollectionChangedAction.Add, 2)], announced);
        Assert.Equal(8, rows.Count);
        Assert.Same(right[1], rows[2]);
        Assert.Same(left[0], rows[4]);
        Assert.Equal(7, rows.IndexOf(rows[7]));
    }

    [Fact]
    public void Clearing_a_side_or_replacing_the_files_resets_the_list_and_hidden_groups_stay_silent()
    {
        var right = new ObservableCollection<CompareCommitRow>();
        var left = new ObservableCollection<CompareCommitRow>();
        var rows = new CompareRowList(right, left);
        rows.Show(false);
        int resets = 0;
        rows.CollectionChanged += (_, e) => resets += e.Action == NotifyCollectionChangedAction.Reset ? 1 : 0;

        right.Add(CommitRow('1'));
        rows.SetFiles([FileRow("a.txt")]);

        Assert.Equal(1, resets);
        Assert.Equal(2, rows.Count);
    }

    [Fact]
    public async Task Picking_a_commit_row_keeps_the_picked_file_and_its_diff_for_the_way_back()
    {
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", true));
        CompareFileRow file = window.Files[0];
        DiffLocation? shown = window.Diff.Location;
        Assert.Same(file, window.SelectedRow);

        window.SelectedRow = window.LeftCommits[0];
        await window.LastCommitLoad;

        Assert.Same(file, window.SelectedFile);
        Assert.Same(window.LeftCommits[0], window.SelectedRow);
        Assert.Equal(shown, window.Diff.Location);
        Assert.True(window.IsShowingCommit);
    }

    [Fact]
    public async Task Picking_a_file_row_loads_its_diff_and_a_reload_picks_the_first_file_again()
    {
        CompareViewModel window = await OpenAsync(new CompareSpec("main", "feature", false));
        Assert.Equal(["feature.txt", "main.txt"], window.Files.Select(file => file.Path));

        window.SelectedRow = window.Files[1];
        await window.LastDiffLoad;

        Assert.Same(window.Files[1], window.SelectedFile);
        Assert.Equal("main.txt", window.Diff.Location!.Path);
        await BlameAppHost.SettleAsync(window.Diff);
    }
}
