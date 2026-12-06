using System.Diagnostics;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using Xunit.Abstractions;

namespace cGitDiff.Tests.History;

[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class HistoryPerfTests
{
    private const int FullHistoryCommits = 50_000;
    private const long HeapLimitBytes = 100L * 1024 * 1024;
    private const string SearchWord = "fix";
    private static readonly TimeSpan FirstPageLimit = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan FirstOpenWithoutGraphLimit = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan FullHistoryLimit = TimeSpan.FromMilliseconds(2000);
    private static readonly TimeSpan SearchLimit = TimeSpan.FromMilliseconds(500);

    private readonly LargeRepoFixture fixture;
    private readonly ITestOutputHelper output;
    private readonly HistoryServiceHarness harness = HistoryServiceHarness.Create(GitTestContext.Shared);

    public HistoryPerfTests(LargeRepoFixture fixture, ITestOutputHelper output)
    {
        this.fixture = fixture;
        this.output = output;
    }

    [Theory]
    [InlineData(HistoryLogScope.Head)]
    [InlineData(HistoryLogScope.AllRefs)]
    public async Task P1_first_page_is_parsed_and_laid_out_within_the_limit(HistoryLogScope scope)
    {
        RepoContext repo = await fixture.OpenAsync();

        PerfResult result = await MeasureAsync($"P1 first 500 commits, scope {scope}", () => LoadFirstPageAsync(repo, new HistoryLogQuery { Scope = scope }));

        PerfMeasure.AssertWithin(result, FirstPageLimit, output);
    }

    // Without a commit-graph git walks the whole history before the first commit, so the first open is slower than P1 allows.
    [Theory]
    [InlineData(HistoryLogScope.Head)]
    [InlineData(HistoryLogScope.AllRefs)]
    public async Task The_very_first_open_of_a_repository_without_a_commit_graph_stays_bounded(HistoryLogScope scope)
    {
        string folder = TempDirectory.Create("history-nograph");

        try
        {
            RepoContext repo = await CloneWithoutCommitGraphAsync(folder);

            PerfResult result = await MeasureAsync($"First open without a commit-graph, scope {scope}", () => LoadFirstPageAsync(repo, new HistoryLogQuery { Scope = scope }));

            PerfMeasure.AssertWithin(result, FirstOpenWithoutGraphLimit, output);
        }
        finally
        {
            TempDirectory.Delete(folder);
        }
    }

    [Theory]
    [InlineData(HistoryLogScope.Head)]
    [InlineData(HistoryLogScope.AllRefs)]
    public async Task P1_first_page_meets_the_limit_once_the_app_has_written_the_commit_graph(HistoryLogScope scope)
    {
        string folder = TempDirectory.Create("history-graphwrite");

        try
        {
            RepoContext repo = await CloneWithoutCommitGraphAsync(folder);
            bool written = await new HistoryCommitGraphWriter(GitTestContext.Shared.Clients).EnsureAsync(repo, CancellationToken.None);

            PerfResult result = await MeasureAsync($"P1 first 500 commits after the app wrote the commit-graph, scope {scope}", () => LoadFirstPageAsync(repo, new HistoryLogQuery { Scope = scope }));

            Assert.True(written);
            PerfMeasure.AssertWithin(result, FirstPageLimit, output);
        }
        finally
        {
            TempDirectory.Delete(folder);
        }
    }

    [Theory]
    [InlineData(HistoryLogScope.Head)]
    [InlineData(HistoryLogScope.AllRefs)]
    public async Task P2_the_full_history_streams_parses_and_lays_out_within_the_limit(HistoryLogScope scope)
    {
        RepoContext repo = await fixture.OpenAsync();
        var query = new HistoryLogQuery { Scope = scope };

        PerfResult result = await PerfMeasure.MeasureAsync($"P2 full history, scope {scope}", async () => await LoadAllAsync(repo, query));

        PerfMeasure.AssertWithin(result, FullHistoryLimit, output);
    }

    [Theory]
    [InlineData(HistoryLogScope.Head)]
    [InlineData(HistoryLogScope.AllRefs)]
    public async Task P2_the_commit_store_and_layout_stay_within_the_heap_limit(HistoryLogScope scope)
    {
        RepoContext repo = await fixture.OpenAsync();
        var query = new HistoryLogQuery { Scope = scope };
        var kept = new List<object>();
        await LoadAllAsync(repo, query);

        long growth = PerfMeasure.MeasureHeapGrowth(() =>
        {
            (HistoryCommitStore store, HistoryGraphLayout layout) = TestAsync.Run(LoadAllAsync(repo, query));
            kept.Add(layout);
            return store;
        });

        (HistoryCommitStore loaded, HistoryGraphLayout loadedLayout) = await LoadAllAsync(repo, query);
        output.WriteLine($"P2 heap growth, scope {scope}: {growth / 1024.0 / 1024.0:F1} MB for {loaded.Count} commits (limit {HeapLimitBytes / 1024 / 1024} MB)");
        output.WriteLine($"P2 lanes, scope {scope}: {loadedLayout.LaneCount} used, {loadedLayout.CutLaneCount} cut, {loaded.UnresolvedParentCount} unresolved parents");
        Assert.True(loaded.Count >= FullHistoryCommits, $"The fixture holds only {loaded.Count} commits.");
        Assert.True(growth <= HeapLimitBytes, $"The commit store grew the heap by {growth / 1024.0 / 1024.0:F1} MB.");
        GC.KeepAlive(kept);
    }

    [Fact]
    public async Task P8_a_message_search_first_page_arrives_within_the_limit()
    {
        RepoContext repo = await fixture.OpenAsync();

        PerfResult result = await MeasureAsync("P8 --grep first page", () => LoadFirstPageAsync(repo, new HistoryLogQuery { Grep = SearchWord }));

        PerfMeasure.AssertWithin(result, SearchLimit, output);
    }

    [Fact]
    public async Task P8_a_reflog_first_page_of_a_long_reflog_arrives_within_the_limit()
    {
        RepoContext repo = await fixture.OpenAsync();
        IReadOnlyList<HistoryReflogEntry> deepest = await harness.Service.GetReflogAsync(repo, "HEAD", PerfRepoFixture.MinimumHeadReflogEntries - 1, 1, CancellationToken.None);
        Assert.True(deepest.Count == 1, $"The fixture HEAD reflog holds fewer than {PerfRepoFixture.MinimumHeadReflogEntries} entries, so P8 would time a short reflog.");

        PerfResult result = await MeasureAsync($"P8 reflog first page of a {PerfRepoFixture.MinimumHeadReflogEntries}+ entry reflog", async () =>
        {
            IReadOnlyList<HistoryReflogEntry> entries = await harness.Service.GetReflogAsync(repo, "HEAD", 0, HistoryCommitBatch.BatchSize, CancellationToken.None);
            Assert.Equal(HistoryCommitBatch.BatchSize, entries.Count);
            return TimeSpan.Zero;
        });

        PerfMeasure.AssertWithin(result, SearchLimit, output);
    }

    private async Task<(HistoryCommitStore Store, HistoryGraphLayout Layout)> LoadAllAsync(RepoContext repo, HistoryLogQuery query)
    {
        var store = new HistoryCommitStore();
        var layout = new HistoryGraphLayout(HistoryGraphLayoutOptions.Default);

        await foreach (HistoryCommitBatch batch in harness.Service.StreamAsync(repo, query, CancellationToken.None))
        {
            store.Append(batch.Commits);
            layout.Extend(store);
        }

        return (store, layout);
    }

    private async Task<RepoContext> CloneWithoutCommitGraphAsync(string folder)
    {
        string target = Path.Combine(folder, "repo");
        GitRequest clone = GitRequest.Write(folder, "clone", "--local", "--no-checkout", "--quiet", fixture.RepoPath, target);
        await GitTestContext.Shared.Runner.RunAsync(clone, CancellationToken.None);
        string info = Path.Combine(target, ".git", "objects", "info");
        await HistoryCommitGraphFiles.RemoveAsync(info);
        return await GitTestContext.Shared.OpenAsync(target);
    }

    private async Task<TimeSpan> LoadFirstPageAsync(RepoContext repo, HistoryLogQuery query)
    {
        long start = Stopwatch.GetTimestamp();
        var store = new HistoryCommitStore();
        var layout = new HistoryGraphLayout(HistoryGraphLayoutOptions.Default);

        await foreach (HistoryCommitBatch batch in harness.Service.StreamAsync(repo, query, CancellationToken.None))
        {
            store.Append(batch.Commits);
            layout.Extend(store);
            Assert.Equal(HistoryCommitBatch.BatchSize, batch.Commits.Length);
            return Stopwatch.GetElapsedTime(start);
        }

        throw new InvalidOperationException("The stream ended without a batch.");
    }

    private static async Task<PerfResult> MeasureAsync(string name, Func<Task<TimeSpan>> work)
    {
        await work();
        var samples = new List<TimeSpan>();

        for (int run = 0; run < PerfMeasure.MeasuredRuns; run++)
        {
            long start = Stopwatch.GetTimestamp();
            TimeSpan reported = await work();
            samples.Add(reported == TimeSpan.Zero ? Stopwatch.GetElapsedTime(start) : reported);
        }

        return new PerfResult(name, samples.Order().ElementAt(samples.Count / 2), samples);
    }
}
