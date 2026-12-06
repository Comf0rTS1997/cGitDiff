namespace cGitDiff.Tests.Git;

public sealed class GitCommandLogTests
{
    [Fact]
    public void Add_assigns_increasing_ids_and_raises_EntryAdded()
    {
        var log = new GitCommandLog();
        var raised = new List<GitCommandLogEntry>();
        log.EntryAdded += (_, entry) => raised.Add(entry);

        GitCommandLogEntry first = log.Add(Draft(GitRunState.Succeeded));
        GitCommandLogEntry second = log.Add(Draft(GitRunState.Succeeded));

        Assert.Equal(1, first.Id);
        Assert.Equal(2, second.Id);
        Assert.Equal([first, second], raised);
    }

    [Fact]
    public void The_ring_keeps_only_the_newest_entries()
    {
        var log = new GitCommandLog(3);

        for (int i = 0; i < 5; i++)
        {
            log.Add(Draft(GitRunState.Succeeded));
        }

        Assert.Equal([3L, 4L, 5L], log.Entries.Select(e => e.Id).ToArray());
    }

    [Fact]
    public void FailedCount_counts_failures_until_acknowledged()
    {
        var log = new GitCommandLog();

        log.Add(Draft(GitRunState.Failed));
        log.Add(Draft(GitRunState.Succeeded));
        log.Add(Draft(GitRunState.Cancelled));
        log.Add(Draft(GitRunState.Failed));

        Assert.Equal(2, log.FailedCount);

        log.AcknowledgeFailures();

        Assert.Equal(0, log.FailedCount);
    }

    [Fact]
    public async Task Add_is_safe_from_many_threads()
    {
        var log = new GitCommandLog(100);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (int i = 0; i < 500; i++)
            {
                log.Add(Draft(GitRunState.Succeeded));
            }
        })));

        Assert.Equal(100, log.Entries.Count);
        Assert.Equal(4000L, log.Entries[^1].Id);
    }

    [Fact]
    public void The_ring_stays_inside_its_byte_budget_even_when_the_entry_count_allows_more()
    {
        const long budget = 200_000;
        var log = new GitCommandLog(2000, budget);

        for (int i = 0; i < 100; i++)
        {
            log.Add(Draft(GitRunState.Succeeded) with { StdoutPreview = new string('x', 10_000) });
        }

        Assert.True(log.Entries.Sum(entry => entry.ApproximateBytes) <= budget);
        Assert.InRange(log.Entries.Count, 1, 19);
        Assert.Equal(100L, log.Entries[^1].Id);
    }

    [Fact]
    public void An_entry_larger_than_the_whole_budget_is_still_kept_alone()
    {
        var log = new GitCommandLog(2000, 1_000);

        log.Add(Draft(GitRunState.Succeeded) with { StdoutPreview = new string('x', 10_000) });

        Assert.Single(log.Entries);
    }

    [Fact]
    public void The_default_log_holds_at_most_the_default_budget_of_previews()
    {
        var log = new GitCommandLog();

        for (int i = 0; i < GitCommandLog.DefaultCapacity; i++)
        {
            log.Add(Draft(GitRunState.Succeeded) with { StdoutPreview = new string('x', GitCommandLog.StdoutPreviewLimit) });
        }

        Assert.True(log.Entries.Sum(entry => entry.ApproximateBytes) <= GitCommandLog.DefaultByteBudget);
    }

    [Fact]
    public void Clearing_the_log_also_clears_the_bytes_it_counts()
    {
        var log = new GitCommandLog(2000, 100_000);
        log.Add(Draft(GitRunState.Succeeded) with { StdoutPreview = new string('x', 20_000) });
        log.Clear();

        for (int i = 0; i < 2; i++)
        {
            log.Add(Draft(GitRunState.Succeeded) with { StdoutPreview = new string('x', 20_000) });
        }

        Assert.Equal(2, log.Entries.Count);
    }

    [Fact]
    public void CommandLine_quotes_arguments_that_contain_spaces()
    {
        GitCommandLogEntry entry = Draft(GitRunState.Succeeded) with { Args = ["commit", "-m", "a message", "say \"hi\""] };

        Assert.Equal("git commit -m \"a message\" \"say \\\"hi\\\"\"", entry.CommandLine);
    }

    private static GitCommandLogEntry Draft(GitRunState state)
    {
        return new GitCommandLogEntry(0, DateTimeOffset.Now, "C:\\repo", ["status"], GitAccess.Read, 0, TimeSpan.Zero, string.Empty, false, string.Empty, state);
    }
}
