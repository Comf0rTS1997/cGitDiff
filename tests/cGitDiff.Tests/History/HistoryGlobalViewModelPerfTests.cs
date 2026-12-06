using System.Diagnostics;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.App;
using Xunit.Abstractions;

namespace cGitDiff.Tests.History;

/// <summary>P3e one level up: from opening the Global view to the first drawable data in the view model, on the 50k repository.</summary>
[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class HistoryGlobalViewModelPerfTests
{
    private static readonly TimeSpan FirstFrameLimit = TimeSpan.FromMilliseconds(500);

    private readonly LargeRepoFixture fixture;
    private readonly ITestOutputHelper output;

    public HistoryGlobalViewModelPerfTests(LargeRepoFixture fixture, ITestOutputHelper output)
    {
        this.fixture = fixture;
        this.output = output;
    }

    [Fact]
    public async Task P3e_the_view_model_shows_the_head_neighbourhood_of_a_50k_repository_while_it_still_streams()
    {
        RepoContext repo = await fixture.OpenAsync();
        await FirstFrameAsync(repo);
        var samples = new List<TimeSpan>();

        for (int run = 0; run < PerfMeasure.MeasuredRuns; run++)
        {
            samples.Add(await FirstFrameAsync(repo));
        }

        var result = new PerfResult("P3e view model first frame 50k", samples.Order().ElementAt(samples.Count / 2), samples);
        PerfMeasure.AssertWithin(result, FirstFrameLimit, output);
    }

    private static async Task<TimeSpan> FirstFrameAsync(RepoContext repo)
    {
        using var host = new HistoryGlobalTestHost(GitTestContext.Shared, repo, new FakeUiDispatcher());
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Model.LayoutChanged += (_, _) =>
        {
            if (host.Model.Layout is { RowCount: > 0 })
            {
                first.TrySetResult();
            }
        };

        long start = Stopwatch.GetTimestamp();
        host.Model.Activate();
        await first.Task;
        TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
        var list = new HistoryGlobalDrawList();
        host.Model.Layout!.QueryDetailed(host.Model.Camera.WorldLeft - 1, host.Model.Camera.WorldRight + 1, true, list);
        Assert.False(host.Model.Layout.IsComplete, "The first frame should not wait for the whole history.");
        host.Model.Deactivate();
        await host.Model.LoadTask;
        return elapsed;
    }
}
