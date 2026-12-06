using cGitDiff.Blame;
using cGitDiff.Core.Diff;
using cGitDiff.History;
using cGitDiff.Tests.Blame;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.History;

/// <summary>The File history page view model over real git in a temp repository, with fakes for the window around it.</summary>
public sealed class HistoryFilePageViewModelTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameAppHost host;

    public HistoryFilePageViewModelTests()
    {
        host = new BlameAppHost(repo);
    }

    public void Dispose()
    {
        host.Dispose();
        repo.Dispose();
    }

    private async Task<HistoryFilePageViewModel> OpenAsync(string path, string? revision)
    {
        await host.FocusAsync();
        HistoryFilePageViewModel page = host.CreateFileHistoryPage();
        await page.ActivateAsync(new HistoryFilePageRequest(path, revision), CancellationToken.None);
        await BlameAppHost.SettleAsync(page.Diff);
        return page;
    }

    private (GitObjectId Add, GitObjectId Edit, GitObjectId Rename, GitObjectId After) RenamedFile()
    {
        GitObjectId add = repo.CommitFile("a.txt", "one\ntwo\nthree\nfour\nfive\nsix\n", "add");
        GitObjectId edit = repo.CommitFile("a.txt", "one\n2\nthree\nfour\nfive\nsix\n", "edit before rename");
        repo.Rename("a.txt", "b.txt");
        GitObjectId rename = repo.Commit("rename");
        GitObjectId after = repo.CommitFile("b.txt", "one\n2\nthree\nfour\nfive\n6\n", "edit after rename");
        repo.CommitFile("other.txt", "x\n", "unrelated");
        return (add, edit, rename, after);
    }

    [Fact]
    public async Task The_list_is_newest_first_follows_the_rename_and_shows_the_name_the_file_had()
    {
        var (add, edit, rename, after) = RenamedFile();

        HistoryFilePageViewModel page = await OpenAsync("b.txt", null);

        Assert.Equal([after, rename, edit, add], page.Rows.Select(row => row.Entry.Header.Id));
        Assert.Equal([string.Empty, "a.txt → b.txt", "a.txt", "a.txt"], page.Rows.Select(row => row.PathText));
        Assert.Equal("4 commits", page.CountText);
        Assert.Null(page.Error);
        Assert.False(page.IsLoading);
    }

    [Fact]
    public async Task The_newest_commit_is_picked_and_its_diff_of_that_file_is_shown_read_only()
    {
        RenamedFile();

        HistoryFilePageViewModel page = await OpenAsync("b.txt", null);
        await BlameWait.UntilAsync(() => page.Diff.Source is not null);

        Assert.Same(page.Rows[0], page.SelectedRow);
        Assert.True(page.Diff.IsReadOnly);
        Assert.Equal("b.txt", page.Diff.Source!.Path);
        Assert.IsType<DiffTarget.CommitVsFirstParent>(page.Diff.Location!.Target);
    }

    [Fact]
    public async Task Picking_the_rename_commit_shows_the_file_as_renamed_in_that_commit()
    {
        RenamedFile();
        HistoryFilePageViewModel page = await OpenAsync("b.txt", null);
        await BlameWait.UntilAsync(() => page.Diff.Source is not null);

        page.SelectedRow = page.Rows[1];
        await BlameWait.UntilAsync(() => page.Diff.Source is { Status: DiffFileChangeStatus.Renamed });

        Assert.Equal(("b.txt", "a.txt"), (page.Diff.Source!.Path, page.Diff.Source.OldPath));
    }

    [Fact]
    public async Task A_start_revision_starts_the_list_at_that_commit_and_picks_it()
    {
        var (_, edit, _, _) = RenamedFile();

        HistoryFilePageViewModel page = await OpenAsync("a.txt", edit.ToString());

        Assert.Equal(edit, page.Rows[0].Entry.Header.Id);
        Assert.Same(page.Rows[0], page.SelectedRow);
        Assert.Equal(2, page.Rows.Count);
    }

    [Fact]
    public async Task A_file_without_history_says_so()
    {
        repo.CommitFile("a.txt", "one\n", "add");

        HistoryFilePageViewModel page = await OpenAsync("nothing.txt", null);

        Assert.Empty(page.Rows);
        Assert.Contains("No committed history", page.Error);
        Assert.Null(page.SelectedRow);
    }

    [Fact]
    public async Task An_unknown_start_revision_is_named_in_the_error()
    {
        repo.CommitFile("a.txt", "one\n", "add");

        HistoryFilePageViewModel page = await OpenAsync("a.txt", "nope");

        Assert.Contains("nope", page.Error);
    }

    [Fact]
    public async Task Blame_opens_at_the_picked_commit_with_the_path_the_file_had_in_it()
    {
        var (_, edit, _, _) = RenamedFile();
        HistoryFilePageViewModel page = await OpenAsync("b.txt", null);
        page.SelectedRow = page.Rows[2];

        await page.OpenBlameCommand.ExecuteAsync(null);

        (WorkspacePageKey key, object? parameter) = Assert.Single(host.Navigator.Navigations);
        Assert.Equal(WorkspacePageKeys.Blame, key);
        Assert.Equal(new BlamePageRequest("a.txt", edit.ToString(), null), parameter);
        Assert.Equal(("a.txt", edit.ToString()), (page.FocusedPath, page.FocusedRevision));
    }

    [Fact]
    public async Task The_row_menu_shows_the_commit_blames_it_and_copies_its_id()
    {
        var (_, _, _, after) = RenamedFile();
        HistoryFilePageViewModel page = await OpenAsync("b.txt", null);
        var items = page.BuildRowMenu(page.Rows[0]);

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)items[0].Command!).ExecuteAsync(null);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)items[1].Command!).ExecuteAsync(null);
        items[2].Command!.Execute(null);

        Assert.Equal(["Show commit in History", "Blame at this commit", "Copy commit id"], items.Select(item => item.Header));
        Assert.Equal(WorkspacePageKeys.History, host.Navigator.Navigations[0].Key);
        Assert.Equal(new HistoryPageRequest(after, null), host.Navigator.Navigations[0].Parameter);
        Assert.Equal(new BlamePageRequest("b.txt", after.ToString(), null), host.Navigator.Navigations[1].Parameter);
        Assert.Equal([after.ToString()], host.Clipboard.Copied);
        await BlameWait.UntilAsync(() => page.Diff.Source is not null);
    }

    [Fact]
    public async Task A_page_without_a_request_says_what_to_do()
    {
        await host.FocusAsync();
        HistoryFilePageViewModel page = host.CreateFileHistoryPage();

        await page.ActivateAsync(null, CancellationToken.None);

        Assert.NotNull(page.Error);
        Assert.Empty(page.Rows);
    }

    [Fact]
    public async Task Leaving_the_page_clears_the_diff_and_stops_loading()
    {
        RenamedFile();
        HistoryFilePageViewModel page = await OpenAsync("b.txt", null);
        await BlameWait.UntilAsync(() => page.Diff.Source is not null);

        page.Deactivate();

        Assert.Null(page.Diff.Source);
    }

    [Fact]
    public async Task A_diff_that_cannot_read_the_file_is_reported_by_the_diff_view_instead_of_escaping_the_load_the_page_starts_by_itself()
    {
        repo.CommitFile("a.txt", "one", "add");
        await host.FocusAsync();
        HistoryFilePageViewModel page = host.CreateFileHistoryPage(host.CreateDiff(new UnreadableDiffService()));

        await page.ActivateAsync(new HistoryFilePageRequest("a.txt", null), CancellationToken.None);
        await page.LastDiffLoad;

        Assert.Contains("denied", page.Diff.ErrorMessage);
        Assert.Null(page.Diff.Source);
    }
}
