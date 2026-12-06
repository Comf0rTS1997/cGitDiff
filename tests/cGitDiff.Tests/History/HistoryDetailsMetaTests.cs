using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Windowing;

namespace cGitDiff.Tests.History;

public sealed class HistoryDetailsMetaTests
{
    private static HistoryTestHost MergeHost()
    {
        IReadOnlyList<HistoryCommitHeader> commits = new HistoryTestGraph()
            .Add("m0", "m1", "s1")
            .Add("m1", "m2")
            .Add("s1", "m2")
            .Add("m2")
            .Commits;
        return new HistoryTestHost(commits);
    }

    [Fact]
    public async Task One_parent_reads_parent_two_read_parents_and_no_parent_reads_root_commit()
    {
        using HistoryTestHost host = MergeHost();

        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("m1"));
        Assert.Equal("parent", host.Details.ParentsLabel);
        Assert.False(host.Details.IsRootCommit);

        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("m0"));
        Assert.Equal("parents", host.Details.ParentsLabel);
        Assert.False(host.Details.IsRootCommit);
        Assert.Equal(2, host.Details.Parents.Count);

        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("m2"));
        Assert.False(host.Details.HasParents);
        Assert.True(host.Details.IsRootCommit);
    }

    [Fact]
    public async Task The_author_name_alone_is_kept_for_the_avatar_and_cleared_for_a_comparison()
    {
        using HistoryTestHost host = MergeHost();

        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("m1"));
        Assert.False(string.IsNullOrEmpty(host.Details.AuthorName));
        Assert.StartsWith(host.Details.AuthorName, host.Details.AuthorText, StringComparison.Ordinal);

        await host.Details.ShowComparisonAsync(host.Repo, HistoryTestGraph.IdOf("m2"), HistoryTestGraph.IdOf("m0"));
        Assert.Equal(string.Empty, host.Details.AuthorName);
    }

    [Fact]
    public async Task A_comparison_is_never_a_root_commit()
    {
        using HistoryTestHost host = MergeHost();
        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("m2"));

        await host.Details.ShowComparisonAsync(host.Repo, HistoryTestGraph.IdOf("m2"), HistoryTestGraph.IdOf("m0"));

        Assert.False(host.Details.IsRootCommit);
        Assert.Equal("No file changes", host.Details.EmptyFilesText);
    }

    [Fact]
    public async Task An_empty_file_list_says_merge_took_first_parent_only_for_a_merge()
    {
        using HistoryTestHost host = MergeHost();

        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("m1"));
        Assert.Equal("No file changes", host.Details.EmptyFilesText);

        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("m0"));
        Assert.Equal("No file changes (merge took first parent)", host.Details.EmptyFilesText);
    }

    [Fact]
    public async Task Open_in_compare_asks_for_a_compare_window_of_the_two_commits()
    {
        using HistoryTestHost host = MergeHost();
        await host.Details.ShowComparisonAsync(host.Repo, HistoryTestGraph.IdOf("m2"), HistoryTestGraph.IdOf("m0"));

        await host.Details.OpenInCompareCommand.ExecuteAsync(null);

        (string method, object?[] arguments) = host.WindowCalls.Calls.Single();
        Assert.Equal("OpenOrActivate", method);
        Assert.StartsWith(WindowingKeys.ComparePrefix, (string)arguments[0]!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_in_compare_does_nothing_while_one_commit_shows()
    {
        using HistoryTestHost host = MergeHost();
        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("m1"));

        await host.Details.OpenInCompareCommand.ExecuteAsync(null);

        Assert.Empty(host.WindowCalls.Calls);
    }

    [Fact]
    public async Task Clear_goes_back_from_the_comparison_to_the_selected_commit()
    {
        using HistoryTestHost host = new(HistoryTestGraph.Linear(50));
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Model.SelectRow((HistoryRowViewModel)host.Model.Rows[2]!);
        host.Model.CompareWithRow((HistoryRowViewModel)host.Model.Rows[10]!);
        await HistoryTestHost.WaitUntilAsync(() => host.Details.IsComparison && !host.Details.IsLoading);
        Assert.True(host.Details.CanClearComparison);

        host.Details.ClearComparisonCommand.Execute(null);
        await HistoryTestHost.WaitUntilAsync(() => !host.Details.IsComparison && host.Details.Title == "c2");

        Assert.Equal(HistoryRowViewModel.NoCommit, host.Model.ComparedCommit);
        Assert.Equal(2, host.Model.SelectedCommit);
        Assert.True(host.Model.IsDetailsOpen);
    }

    [Fact]
    public async Task The_header_hint_says_how_to_compare_and_why_the_graph_is_hidden_while_filtering()
    {
        using HistoryTestHost host = new(HistoryTestGraph.Linear(40));
        await host.Model.ActivateAsync(null, CancellationToken.None);
        Assert.Equal(" · Ctrl+click two commits to compare", host.Model.StatusHint);

        host.Model.SearchText = "c1";
        await HistoryTestHost.WaitUntilAsync(() => host.Model.IsFiltered);

        Assert.Equal(" · graph hidden while filtering · Ctrl+click two commits to compare", host.Model.StatusHint);
    }
}
