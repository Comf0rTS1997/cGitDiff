using cGitDiff.Blame;
using cGitDiff.History;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Blame;

/// <summary>The Blame page view model over real git in a temp repository, with fakes for the window around it.</summary>
public sealed class BlamePageViewModelTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameAppHost host;

    public BlamePageViewModelTests()
    {
        host = new BlameAppHost(repo);
    }

    public void Dispose()
    {
        host.Dispose();
        repo.Dispose();
    }

    private void AssertNavigation(int index, WorkspacePageKey key, object expected)
    {
        (WorkspacePageKey actualKey, object? actual) = host.Navigator.Navigations[index];
        Assert.Equal(key, actualKey);
        Assert.Equal(expected, actual);
    }

    private async Task<BlamePageViewModel> OpenAsync(string path, string? revision)
    {
        await host.FocusAsync();
        BlamePageViewModel page = host.CreateBlamePage();
        await page.ActivateAsync(new BlamePageRequest(path, revision, null), CancellationToken.None);
        return page;
    }

    [Fact]
    public async Task Opening_a_file_shows_its_text_and_annotates_every_line()
    {
        repo.CommitFile("f.txt", "a\nb\nc\n", "first");

        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        Assert.Equal("a\nb\nc\n", page.Text);
        Assert.True(page.Lines.IsComplete);
        Assert.Null(page.Error);
        Assert.False(page.IsLoading);
        Assert.Equal("3 lines", page.StatusText);
    }

    [Fact]
    public async Task A_file_that_is_not_in_the_revision_shows_the_git_message_instead_of_lines()
    {
        repo.CommitFile("f.txt", "a\n", "first");

        BlamePageViewModel page = await OpenAsync("missing.txt", "HEAD");

        Assert.Contains("missing.txt", page.Error);
        Assert.Equal(0, page.Lines.LineCount);
        Assert.False(page.IsLoading);
    }

    [Fact]
    public async Task A_revision_that_does_not_exist_is_named_in_the_error()
    {
        repo.CommitFile("f.txt", "a\n", "first");

        BlamePageViewModel page = await OpenAsync("f.txt", "no-such-branch");

        Assert.Contains("no-such-branch", page.Error);
    }

    [Fact]
    public async Task A_page_without_a_request_says_what_to_do_instead_of_failing()
    {
        await host.FocusAsync();
        BlamePageViewModel page = host.CreateBlamePage();

        await page.ActivateAsync(null, CancellationToken.None);

        Assert.NotNull(page.Error);
        Assert.Equal(string.Empty, page.Text);
    }

    [Fact]
    public async Task A_null_revision_blames_the_working_copy_and_shows_it_in_the_revision_box()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        repo.Write("f.txt", "a\nlocal\n");

        BlamePageViewModel page = await OpenAsync("f.txt", null);

        Assert.Equal(BlamePageViewModel.WorkingCopyText, page.RevisionText);
        Assert.True(page.Lines.CommitAt(2)!.IsUncommitted);
        Assert.Equal("a\nlocal\n", page.Text);
    }

    [Fact]
    public async Task Blame_before_this_change_opens_the_parent_revision_with_the_old_path_and_says_so()
    {
        GitObjectId first = repo.CommitFile("old.txt", "keep\nchange\nmore\nlines\nhere\n", "first");
        repo.Rename("old.txt", "new.txt");
        repo.Commit("rename");
        repo.CommitFile("new.txt", "keep\nchanged\nmore\nlines\nhere\n", "edit");
        BlamePageViewModel page = await OpenAsync("new.txt", "HEAD");
        await page.ShowCardAsync(2, CancellationToken.None);

        Assert.True(page.Card!.CanBlameBefore);
        await page.Card.BlameBeforeCommand.ExecuteAsync(null);

        (WorkspacePageKey key, object? parameter) = host.Navigator.Navigations.Last();
        var request = Assert.IsType<BlamePageRequest>(parameter);
        Assert.Equal(WorkspacePageKeys.Blame, key);
        Assert.Equal("new.txt", request.Path);
        Assert.NotEqual(first.ToString(), request.Revision);
        Assert.Equal(GitObjectId.Parse(request.Revision!), await host.Kit.Logs.ResolveAsync(host.Context, "HEAD~", CancellationToken.None));
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Info && toast.Text.Contains("before"));
        Assert.Null(page.Card);
    }

    [Fact]
    public async Task A_line_of_the_commit_that_added_the_file_cannot_be_blamed_further_back()
    {
        repo.CommitFile("f.txt", "a\nb\n", "first");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        await page.ShowCardAsync(1, CancellationToken.None);

        Assert.False(page.Card!.CanBlameBefore);
        Assert.False(page.Card.BlameBeforeCommand.CanExecute(null));
        Assert.Contains("added", page.Card.BlameBeforeToolTip);
    }

    [Fact]
    public async Task A_line_that_is_only_in_the_working_copy_has_a_card_without_a_commit_to_open()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        repo.Write("f.txt", "a\nlocal\n");
        BlamePageViewModel page = await OpenAsync("f.txt", null);

        await page.ShowCardAsync(2, CancellationToken.None);

        Assert.True(page.Card!.IsUncommitted);
        Assert.False(page.Card.OpenCommitCommand.CanExecute(null));
        Assert.False(page.Card.ShowDiffCommand.CanExecute(null));
    }

    [Fact]
    public async Task Open_commit_shows_the_commit_in_history_and_diff_opens_the_file_history_at_it()
    {
        repo.CommitFile("f.txt", "a\nb\n", "first");
        GitObjectId second = repo.CommitFile("f.txt", "a\nB\n", "second");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");
        await page.ShowCardAsync(2, CancellationToken.None);

        await page.Card!.OpenCommitCommand.ExecuteAsync(null);
        await page.ShowCardAsync(2, CancellationToken.None);
        await page.Card!.ShowDiffCommand.ExecuteAsync(null);

        AssertNavigation(0, WorkspacePageKeys.History, new HistoryPageRequest(second, null));
        AssertNavigation(1, WorkspacePageKeys.FileHistory, new HistoryFilePageRequest("f.txt", second.ToString()));
    }

    [Fact]
    public async Task The_card_reads_the_full_message_of_the_commit()
    {
        repo.Write("f.txt", "a\n");
        repo.Git("add", "-A");
        repo.Git("commit", "-m", "the subject", "-m", "the body of the message");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        await page.ShowCardAsync(1, CancellationToken.None);

        Assert.Equal("the subject", page.Card!.Summary);
        Assert.Equal("the body of the message", page.Card.Body);
        Assert.True(page.Card.HasBody);
    }

    [Fact]
    public async Task A_line_without_an_annotation_has_no_card()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        await page.ShowCardAsync(99, CancellationToken.None);

        Assert.Null(page.Card);
    }

    [Fact]
    public async Task Copying_the_commit_id_from_the_card_copies_the_full_id()
    {
        GitObjectId first = repo.CommitFile("f.txt", "a\n", "first");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");
        await page.ShowCardAsync(1, CancellationToken.None);

        page.Card!.CopyShaCommand.Execute(null);

        Assert.Equal([first.ToString()], host.Clipboard.Copied);
    }

    [Fact]
    public async Task Switching_an_option_keeps_it_for_the_next_file_and_blames_again()
    {
        repo.CommitFile("f.txt", "x\ny\n", "first");
        repo.CommitFile("f.txt", "  x\n  y\n", "reindent");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");
        GitObjectId reindent = page.Lines.CommitAt(1)!.Id;

        page.IgnoreWhitespace = true;
        await BlameWait.UntilAsync(() => !page.IsLoading && page.Lines.IsComplete && page.Lines.CommitAt(1)!.Id != reindent);

        Assert.True(host.Settings.Store.Get<BlameSettings>().IgnoreWhitespace);
        Assert.False(host.Settings.Store.Get<BlameSettings>().DetectMoves);
    }

    [Fact]
    public async Task The_saved_options_are_restored_when_a_page_opens()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        host.Settings.Store.Update<BlameSettings>(settings => settings with { DetectMoves = true });

        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        Assert.True(page.DetectMoves);
        Assert.False(page.IgnoreWhitespace);
    }

    [Fact]
    public async Task Picking_another_revision_opens_the_blame_at_it_and_the_same_one_does_nothing()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        page.RevisionText = "main";
        await page.ApplyRevisionCommand.ExecuteAsync(null);
        page.RevisionText = "HEAD";
        await page.ApplyRevisionCommand.ExecuteAsync(null);
        page.RevisionText = BlamePageViewModel.WorkingCopyText;
        await page.ApplyRevisionCommand.ExecuteAsync(null);

        Assert.Equal(2, host.Navigator.Navigations.Count);
        AssertNavigation(0, WorkspacePageKeys.Blame, new BlamePageRequest("f.txt", "main", null));
        AssertNavigation(1, WorkspacePageKeys.Blame, new BlamePageRequest("f.txt", null, null));
    }

    [Fact]
    public async Task The_revision_box_offers_the_working_copy_head_branches_and_tags()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        repo.Branch("feature");
        repo.Tag("v1");

        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        Assert.Equal([BlamePageViewModel.WorkingCopyText, "HEAD"], page.RevisionChoices.Take(2));
        Assert.Equal(["feature", "main", "v1"], page.RevisionChoices.Skip(2).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_more_menu_copies_the_path_and_reloads()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        var items = page.BuildMoreMenu();
        items[0].Command!.Execute(null);

        Assert.Equal(["Copy path", "Reload"], items.Select(item => item.Header));
        Assert.Equal(["f.txt"], host.Clipboard.Copied);
    }

    [Fact]
    public async Task The_file_history_button_opens_the_history_of_the_file_at_the_revision()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        await page.OpenFileHistoryCommand.ExecuteAsync(null);

        Assert.Single(host.Navigator.Navigations);
        AssertNavigation(0, WorkspacePageKeys.FileHistory, new HistoryFilePageRequest("f.txt", "HEAD"));
    }

    [Fact]
    public async Task A_binary_file_says_so_and_has_no_lines()
    {
        File.WriteAllBytes(Path.Combine(repo.Path, "b.bin"), [1, 0, 2]);
        repo.Commit("binary");

        BlamePageViewModel page = await OpenAsync("b.bin", "HEAD");

        Assert.Contains("binary", page.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(string.Empty, page.Text);
    }

    [Fact]
    public async Task The_line_to_focus_is_scrolled_to_once_the_text_is_there()
    {
        repo.CommitFile("f.txt", "a\nb\nc\n", "first");
        await host.FocusAsync();
        BlamePageViewModel page = host.CreateBlamePage();
        var requested = new List<int>();
        page.ScrollToLineRequested += (_, line) => requested.Add(line);

        await page.ActivateAsync(new BlamePageRequest("f.txt", "HEAD", 2), CancellationToken.None);

        Assert.Equal([2], requested);
    }

    [Fact]
    public async Task A_load_that_was_superseded_never_writes_into_the_map_of_the_load_that_replaced_it()
    {
        await host.FocusAsync();
        var blame = new GatedBlameService();
        BlamePageViewModel page = host.CreateBlamePage(blame, host.Kit.Logs);
        Task first = page.ActivateAsync(new BlamePageRequest("f.txt", "HEAD", null), CancellationToken.None);
        await blame.FirstStreamStarted.Task;

        page.IgnoreWhitespace = true;
        await BlameWait.UntilAsync(() => !page.IsLoading && page.Lines.IsComplete);
        blame.FirstStreamGate.SetResult();
        await first;

        Assert.Equal(GatedBlameService.FreshCommit.Id, page.Lines.CommitAt(1)!.Id);
        Assert.Equal(GatedBlameService.FreshCommit.Id, page.Lines.CommitAt(2)!.Id);
    }

    [Fact]
    public async Task A_directory_in_place_of_a_file_shows_a_message_and_a_reload_after_a_switch_does_not_escape()
    {
        repo.CommitFile("sub/inner.txt", "one", "first");
        await host.FocusAsync();
        BlamePageViewModel page = host.CreateBlamePage();

        await page.ActivateAsync(new BlamePageRequest("sub", null, null), CancellationToken.None);
        page.IgnoreWhitespace = true;
        await BlameWait.UntilAsync(() => !page.IsLoading);

        Assert.NotNull(page.Error);
        Assert.Equal(string.Empty, page.Text);
    }

    [Fact]
    public async Task A_commit_record_git_cannot_be_read_back_shows_as_the_card_text_instead_of_escaping()
    {
        repo.CommitFile("f.txt", "one", "first");
        await host.FocusAsync();
        BlamePageViewModel page = host.CreateBlamePage(host.Kit.Blame, new FailingDetailsLogService());
        await page.ActivateAsync(new BlamePageRequest("f.txt", "HEAD", null), CancellationToken.None);

        await page.ShowCardAsync(1, CancellationToken.None);

        Assert.Contains("could not be read", page.Card!.Body);
    }
}
