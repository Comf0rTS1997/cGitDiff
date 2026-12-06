using cGitDiff.Blame;
using cGitDiff.Core.Blame;
using cGitDiff.Core.Repo;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Blame;

/// <summary>The header of the Blame page: the file list, the revision pill, Back to HEAD, the missing-file state and the card's new lines.</summary>
public sealed class BlameHeaderTests : IDisposable
{
    private const int ShortLength = 7;

    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameAppHost host;

    public BlameHeaderTests()
    {
        host = new BlameAppHost(repo);
    }

    public void Dispose()
    {
        host.Dispose();
        repo.Dispose();
    }

    private async Task<BlamePageViewModel> OpenAsync(string path, string? revision)
    {
        await host.FocusAsync();
        BlamePageViewModel page = host.CreateBlamePage();
        await page.ActivateAsync(new BlamePageRequest(path, revision, null), CancellationToken.None);
        return page;
    }

    private void AssertNavigation(int index, object expected)
    {
        (WorkspacePageKey key, object? actual) = host.Navigator.Navigations[index];
        Assert.Equal(WorkspacePageKeys.Blame, key);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void The_age_opacities_have_one_value_per_bucket_and_fade_from_opaque()
    {
        Assert.Equal(BlameAgeBuckets.BucketCount, BlameAgeOpacity.Values.Count);
        Assert.Equal(1, BlameAgeOpacity.Values[0]);
        Assert.Equal(BlameAgeOpacity.Values.OrderByDescending(value => value), BlameAgeOpacity.Values);
    }

    [Fact]
    public async Task At_head_the_pill_names_the_commit_and_HEAD_and_there_is_no_way_back_to_head()
    {
        GitObjectId head = repo.CommitFile("f.txt", "a\n", "first");

        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        Assert.True(page.IsAtHead);
        Assert.Equal($"{head.ToShortString(ShortLength)} · HEAD", page.RevisionBadgeText);
        Assert.False(page.BackToHeadCommand.CanExecute(null));
    }

    [Fact]
    public async Task The_working_copy_counts_as_head()
    {
        repo.CommitFile("f.txt", "a\n", "first");

        BlamePageViewModel page = await OpenAsync("f.txt", null);

        Assert.True(page.IsAtHead);
        Assert.Equal(BlamePageViewModel.WorkingCopyText, page.RevisionBadgeText);
    }

    [Fact]
    public async Task An_older_commit_shows_its_id_and_the_tag_on_it_and_Back_to_HEAD_opens_the_working_copy()
    {
        GitObjectId first = repo.CommitFile("f.txt", "a\n", "first");
        repo.Tag("v1");
        repo.CommitFile("f.txt", "a\nb\n", "second");

        BlamePageViewModel page = await OpenAsync("f.txt", first.ToString());

        Assert.False(page.IsAtHead);
        Assert.Equal($"{first.ToShortString(ShortLength)} · v1", page.RevisionBadgeText);
        Assert.True(page.BackToHeadCommand.CanExecute(null));

        await page.BackToHeadCommand.ExecuteAsync(null);

        Assert.Single(host.Navigator.Navigations);
        AssertNavigation(0, new BlamePageRequest("f.txt", null, null));
    }

    [Fact]
    public async Task A_commit_with_no_ref_on_it_shows_only_its_id()
    {
        GitObjectId first = repo.CommitFile("f.txt", "a\n", "first");
        repo.CommitFile("f.txt", "a\nb\n", "second");

        BlamePageViewModel page = await OpenAsync("f.txt", first.ToString());

        Assert.Equal(first.ToShortString(ShortLength), page.RevisionBadgeText);
    }

    [Fact]
    public async Task The_pill_opens_the_picker_and_escape_puts_the_text_back()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        page.PickRevisionCommand.Execute(null);
        page.RevisionText = "feature";
        Assert.True(page.IsPickingRevision);

        page.CancelPickRevisionCommand.Execute(null);

        Assert.False(page.IsPickingRevision);
        Assert.Equal("HEAD", page.RevisionText);
    }

    [Fact]
    public async Task Applying_the_picked_revision_closes_the_picker()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");
        page.PickRevisionCommand.Execute(null);

        page.RevisionText = "main";
        await page.ApplyRevisionCommand.ExecuteAsync(null);

        Assert.False(page.IsPickingRevision);
        AssertNavigation(0, new BlamePageRequest("f.txt", "main", null));
    }

    [Fact]
    public async Task The_file_box_lists_the_files_of_the_revision()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        repo.CommitFile("sub/g.txt", "b\n", "second");

        BlamePageViewModel atHead = await OpenAsync("f.txt", "HEAD");
        BlamePageViewModel before = await OpenAsync("f.txt", "HEAD~1");

        Assert.Equal(["f.txt", "sub/g.txt"], atHead.FileChoices.Order(StringComparer.Ordinal));
        Assert.Equal(["f.txt"], before.FileChoices);
    }

    [Fact]
    public async Task The_file_box_of_the_working_copy_lists_the_tracked_files()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        repo.Write("untracked.txt", "x\n");

        BlamePageViewModel page = await OpenAsync("f.txt", null);

        Assert.Equal(["f.txt"], page.FileChoices);
    }

    [Fact]
    public async Task Picking_another_file_opens_the_blame_at_it_and_the_same_file_does_nothing()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        repo.CommitFile("sub/g.txt", "b\n", "second");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        page.PathText = "f.txt";
        await page.ApplyPathCommand.ExecuteAsync(null);
        page.PathText = " sub/g.txt ";
        await page.ApplyPathCommand.ExecuteAsync(null);

        Assert.Single(host.Navigator.Navigations);
        AssertNavigation(0, new BlamePageRequest("sub/g.txt", "HEAD", null));
    }

    [Fact]
    public async Task An_empty_file_box_goes_back_to_the_current_file()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        page.PathText = "  ";
        await page.ApplyPathCommand.ExecuteAsync(null);

        Assert.Equal("f.txt", page.PathText);
        Assert.Empty(host.Navigator.Navigations);
    }

    [Fact]
    public async Task A_file_that_was_added_later_says_it_is_missing_and_where_it_was_added()
    {
        GitObjectId first = repo.CommitFile("f.txt", "a\n", "first");
        GitObjectId added = repo.CommitFile("g.txt", "b\n", "add g");

        BlamePageViewModel page = await OpenAsync("g.txt", first.ToString());

        Assert.True(page.IsFileMissing);
        Assert.Equal($"g.txt does not exist at {first.ToShortString(ShortLength)}", page.Error);
        Assert.Equal(added.ToShortString(ShortLength), page.AddedInSha);
        Assert.Equal("add g", page.AddedInSubject);
        Assert.True(page.HasAddedIn);
        Assert.Equal(string.Empty, page.Text);
    }

    [Fact]
    public async Task A_file_that_never_existed_is_missing_without_an_added_in_line()
    {
        repo.CommitFile("f.txt", "a\n", "first");

        BlamePageViewModel page = await OpenAsync("nothing.txt", "HEAD");

        Assert.True(page.IsFileMissing);
        Assert.Contains("nothing.txt does not exist at HEAD", page.Error);
        Assert.False(page.HasAddedIn);
    }

    [Fact]
    public async Task A_file_gone_from_the_working_copy_says_so()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        repo.Git("rm", "-f", "f.txt");

        BlamePageViewModel page = await OpenAsync("f.txt", null);

        Assert.True(page.IsFileMissing);
        Assert.Equal("f.txt does not exist in the working copy", page.Error);
    }

    [Fact]
    public async Task A_reload_clears_the_missing_file_state()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        repo.Git("rm", "-f", "f.txt");
        BlamePageViewModel page = await OpenAsync("f.txt", null);
        repo.Write("f.txt", "back\n");
        repo.Git("add", "f.txt");

        await page.ReloadCommand.ExecuteAsync(null);

        Assert.False(page.IsFileMissing);
        Assert.Null(page.Error);
        Assert.False(page.HasAddedIn);
    }

    [Fact]
    public async Task The_card_has_the_age_the_id_with_the_date_and_a_close_button()
    {
        GitObjectId first = repo.CommitFile("f.txt", "a\n", "first");
        BlamePageViewModel page = await OpenAsync("f.txt", "HEAD");

        await page.ShowCardAsync(1, CancellationToken.None);

        Assert.NotNull(page.Card);
        Assert.NotEqual(string.Empty, page.Card.AgeText);
        Assert.StartsWith($"{first.ToShortString(ShortLength)} · ", page.Card.ShaDateText);

        page.Card.CloseCommand.Execute(null);

        Assert.Null(page.Card);
    }

    [Fact]
    public async Task The_card_of_a_line_that_is_not_committed_has_no_age_or_id()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        repo.Write("f.txt", "a\nlocal\n");
        BlamePageViewModel page = await OpenAsync("f.txt", null);

        await page.ShowCardAsync(2, CancellationToken.None);

        Assert.Equal(string.Empty, page.Card!.AgeText);
        Assert.Equal(string.Empty, page.Card.ShaDateText);
    }

    [Fact]
    public async Task The_service_lists_the_files_of_a_revision_and_names_a_revision_that_does_not_resolve()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        await host.FocusAsync();

        IReadOnlyList<string> files = await host.Kit.Blame.ListFilesAsync(host.Context, "HEAD", CancellationToken.None);

        Assert.Equal(["f.txt"], files);
        await Assert.ThrowsAsync<cGitDiff.Core.Blame.BlameRevisionNotFoundException>(() => host.Kit.Blame.ListFilesAsync(host.Context, "no-such-ref", CancellationToken.None));
    }
}
