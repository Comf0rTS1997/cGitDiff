using cGitDiff.Core.Diff;
using cGitDiff.Core.History;
using cGitDiff.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryDetailsViewModelTests
{
    private static DiffFileChange Change(string path, DiffFileChangeStatus status)
    {
        return new DiffFileChange(path, null, status, false, null, null, 1, 0);
    }

    private static async Task<HistoryTestHost> ShownAsync(Action<HistoryTestHost>? prepare, string subject)
    {
        var host = new HistoryTestHost(HistoryTestGraph.Linear(20));
        prepare?.Invoke(host);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf(subject));
        return host;
    }

    [Fact]
    public async Task A_commit_shows_its_author_parents_and_message_body()
    {
        using HistoryTestHost host = await ShownAsync(null, "c4");

        Assert.Equal("c4", host.Details.Title);
        Assert.Equal("Test User <test@example.com>", host.Details.AuthorText);
        Assert.Equal(7, host.Details.ShortSha.Length);
        Assert.Equal("body of c4", host.Details.Body);
        Assert.True(host.Details.HasBody);
        Assert.Equal([HistoryTestGraph.IdOf("c5")], host.Details.Parents.Select(parent => parent.Id).ToArray());
        Assert.False(host.Details.IsComparison);
        Assert.Null(host.Details.SignatureBadge);
    }

    [Theory]
    [InlineData(HistoryCommitSignature.Good, "Signed")]
    [InlineData(HistoryCommitSignature.Bad, "Bad signature")]
    [InlineData(HistoryCommitSignature.GoodExpired, "Signed, not verified")]
    public async Task The_signature_state_becomes_a_badge(HistoryCommitSignature signature, string badge)
    {
        using HistoryTestHost host = await ShownAsync(h => h.Logs.Signature = signature, "c2");

        Assert.Equal(badge, host.Details.SignatureBadge);
    }

    [Fact]
    public async Task The_topmost_file_of_the_tree_is_picked_and_its_diff_is_loaded_read_only()
    {
        using HistoryTestHost host = await ShownAsync(
            h =>
            {
                h.Logs.Files.Add(Change("src/a.cs", DiffFileChangeStatus.Modified));
                h.Logs.Files.Add(Change("docs/b.md", DiffFileChangeStatus.Added));
            },
            "c3");

        await HistoryTestHost.WaitUntilAsync(() => host.Details.Diff.Source is not null);

        Assert.Equal(["src/a.cs", "docs/b.md"], host.Details.Files.Select(file => file.Path).ToArray());
        Assert.Equal("a.cs", host.Details.Files[0].Name);
        Assert.Equal("src", host.Details.Files[0].Folder);
        Assert.Equal("A", host.Details.Files[1].StatusLetter);
        Assert.Equal("Files (2)", host.Details.FilesHeader);
        Assert.True(host.Details.Diff.IsReadOnly);
        Assert.Equal(new DiffTarget.CommitVsFirstParent(HistoryTestGraph.IdOf("c3")), host.Diffs.FileDiffRequests[0].Target);
        Assert.Equal("docs/b.md", host.Details.Diff.Source!.Path);
    }

    [Fact]
    public async Task Picking_another_file_shows_its_diff()
    {
        using HistoryTestHost host = await ShownAsync(
            h =>
            {
                h.Logs.Files.Add(Change("a.txt", DiffFileChangeStatus.Modified));
                h.Logs.Files.Add(Change("b.txt", DiffFileChangeStatus.Deleted));
            },
            "c3");
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Diff.Source?.Path == "a.txt");

        host.Details.SelectedFile = host.Details.Files[1];
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Diff.Source?.Path == "b.txt");

        Assert.Equal(["a.txt", "b.txt"], host.Diffs.FileDiffRequests.Select(request => request.Path).ToArray());
    }

    [Fact]
    public async Task A_commit_without_files_clears_the_diff()
    {
        using HistoryTestHost host = await ShownAsync(null, "c3");

        Assert.Empty(host.Details.Files);
        Assert.False(host.Details.HasFiles);
        Assert.Null(host.Details.Diff.Source);
    }

    [Fact]
    public async Task A_comparison_lists_the_files_that_differ_between_the_two_commits()
    {
        using HistoryTestHost host = await ShownAsync(null, "c3");
        host.Diffs.Changes.Add(Change("x.txt", DiffFileChangeStatus.Modified));

        await host.Details.ShowComparisonAsync(host.Repo, HistoryTestGraph.IdOf("c9"), HistoryTestGraph.IdOf("c2"));

        Assert.True(host.Details.IsComparison);
        Assert.Equal("1 files differ", host.Details.FilesHeader);
        Assert.False(host.Details.HasParents);
        Assert.Equal(HistoryTestGraph.IdOf("c9"), host.Details.ComparisonFrom);
        Assert.Equal(HistoryTestGraph.IdOf("c2"), host.Details.ComparisonTo);
        Assert.Empty(host.Details.BuildMoreMenu());
    }

    [Fact]
    public async Task A_git_failure_shows_in_the_pane_instead_of_throwing()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(10));
        host.Logs.DetailsFailure = new GitError(["log"], 128, "fatal: bad object");
        await host.Model.ActivateAsync(null, CancellationToken.None);

        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("c1"));

        Assert.Equal("bad object", host.Details.Error);
        Assert.False(host.Details.IsLoading);
    }

    [Fact]
    public async Task Clicking_a_parent_shows_it_when_no_host_listens_and_forwards_it_when_one_does()
    {
        using HistoryTestHost host = await ShownAsync(null, "c4");

        host.Details.ShowParentCommand.Execute(host.Details.Parents[0]);
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c5");

        List<GitObjectId> forwarded = [];
        host.Details.ParentRequested += (_, id) => forwarded.Add(id);
        host.Details.ShowParentCommand.Execute(host.Details.Parents[0]);

        Assert.Equal([HistoryTestGraph.IdOf("c6")], forwarded);
    }

    [Fact]
    public async Task The_action_buttons_run_the_commit_actions_on_the_shown_commit()
    {
        using HistoryTestHost host = await ShownAsync(null, "c4");

        host.Details.CherryPickCommand.Execute(null);
        await HistoryTestHost.WaitUntilAsync(() => host.MergeCalls.Calls.Count == 1);
        host.Details.CopyShaCommand.Execute(null);

        Assert.Equal("CherryPickAsync", host.MergeCalls.Calls[0].Method);
        Assert.Equal(HistoryTestGraph.IdOf("c4").ToString(), host.Clipboard.Copied.Single());
        Assert.NotEmpty(host.Details.BuildMoreMenu());
    }
}
