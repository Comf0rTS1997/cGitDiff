using System.Diagnostics;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using Xunit.Abstractions;

namespace cGitDiff.Tests.History;

[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class HistoryGlobalReplayPlanPerfTests
{
    private const int MinimumCommits = 100_000;
    private const long BytesPerCommitLimit = 24;
    private const int LookupCalls = 1_000_000;
    private const int SmallPlanCommits = 10_000;
    private const double LookupLimitMicroseconds = 2.0;
    private const double MicrosecondsPerSecond = 1_000_000.0;
    private const int RandomSeed = 17;
    private static readonly TimeSpan BuildLimit = TimeSpan.FromMilliseconds(250);

    private readonly HugeRepoFixture huge;
    private readonly ITestOutputHelper output;

    public HistoryGlobalReplayPlanPerfTests(HugeRepoFixture huge, ITestOutputHelper output)
    {
        this.huge = huge;
        this.output = output;
    }

    [Fact]
    public async Task R11_building_the_plan_of_100k_commits_takes_at_most_250_ms()
    {
        HistoryGlobalLayout layout = await LoadAsync();
        Assert.True(layout.RowCount >= MinimumCommits, $"The fixture holds only {layout.RowCount} rows.");

        PerfResult result = PerfMeasure.Measure("R11 replay plan build 100k", () => HistoryGlobalReplayPlan.Build(layout, CancellationToken.None));

        PerfMeasure.AssertWithin(result, BuildLimit, output);
    }

    [Fact]
    public async Task R11_a_plan_of_100k_commits_keeps_at_most_24_bytes_per_commit()
    {
        HistoryGlobalLayout layout = await LoadAsync();
        HistoryGlobalReplayPlan warmup = HistoryGlobalReplayPlan.Build(layout, CancellationToken.None);
        Assert.True(warmup.Count >= MinimumCommits);

        long growth = PerfMeasure.MeasureHeapGrowth(() => HistoryGlobalReplayPlan.Build(layout, CancellationToken.None));

        double perCommit = (double)growth / layout.RowCount;
        output.WriteLine($"R11 plan memory: {growth / 1024.0:F0} KB for {layout.RowCount} commits, {perCommit:F1} bytes per commit (limit {BytesPerCommitLimit})");
        Assert.True(perCommit <= BytesPerCommitLimit, $"The plan keeps {perCommit:F1} bytes per commit.");
        GC.KeepAlive(layout);
        GC.KeepAlive(warmup);
    }

    [Fact]
    public async Task R11_the_plan_of_the_fixture_is_well_formed_and_holds_every_row()
    {
        HistoryGlobalLayout layout = await LoadAsync();

        HistoryGlobalReplayPlan plan = HistoryGlobalReplayPlan.Build(layout, CancellationToken.None);

        HistoryGlobalReplayPlanFixture.AssertWellFormed(layout, plan);
        output.WriteLine($"R11 plan of {plan.Count} commits spans {plan.EndSeconds - plan.StartSeconds} s, default speed {HistoryGlobalReplayClock.DefaultSpeed(plan.EndSeconds - plan.StartSeconds)}");
    }

    [Fact]
    public async Task R11_looking_up_a_count_or_a_row_costs_the_same_on_10k_and_100k_commits()
    {
        HistoryGlobalLayout big = await LoadAsync();
        HistoryGlobalReplayPlan bigPlan = HistoryGlobalReplayPlan.Build(big, CancellationToken.None);
        HistoryGlobalReplayPlan smallPlan = BuildSmallPlan();

        double smallCost = MicrosecondsPerLookup(smallPlan);
        double bigCost = MicrosecondsPerLookup(bigPlan);

        output.WriteLine($"R11 lookup: {smallCost:F3} us per CountAt + IsRevealed on {smallPlan.Count} commits, {bigCost:F3} us on {bigPlan.Count} commits (limit {LookupLimitMicroseconds} us)");
        Assert.True(smallCost <= LookupLimitMicroseconds, $"A lookup took {smallCost:F3} us on the small plan.");
        Assert.True(bigCost <= LookupLimitMicroseconds, $"A lookup took {bigCost:F3} us on the big plan.");
    }

    private static HistoryGlobalReplayPlan BuildSmallPlan()
    {
        using HistoryGlobalLayout layout = HistoryGlobalReplayPlanFixture.LayoutOf(HistoryGlobalTestKit.Linear(SmallPlanCommits));
        return HistoryGlobalReplayPlan.Build(layout, CancellationToken.None);
    }

    private static double MicrosecondsPerLookup(HistoryGlobalReplayPlan plan)
    {
        var random = new Random(RandomSeed);
        var reveal = new HistoryGlobalReveal(plan, plan.Count / 2);
        long span = Math.Max(1, plan.EndSeconds - plan.StartSeconds);
        int revealed = 0;
        long start = Stopwatch.GetTimestamp();

        for (int call = 0; call < LookupCalls; call++)
        {
            int count = plan.CountAt(plan.StartSeconds + random.NextInt64(span));
            revealed += reveal.IsRevealed(count % plan.Count) ? 1 : 0;
        }

        TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
        GC.KeepAlive(revealed);
        return elapsed.TotalSeconds * MicrosecondsPerSecond / LookupCalls;
    }

    private async Task<HistoryGlobalLayout> LoadAsync()
    {
        RepoContext repo = await huge.OpenAsync();
        (HistoryGlobalLayout layout, _) = await HistoryGlobalTestKit.LoadWithRefsAsync(repo, GitTestContext.Shared);
        return layout;
    }
}
