using cGitDiff.Core.Bisect;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;
using static cGitDiff.Tests.History.HistoryGlobalReplayRenderKit;

namespace cGitDiff.Tests.History;

/// <summary>R7 and R11 for the zoomed-out map: a growing reveal only marks its new rows, and the bisect marks stay as in the full map.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalReplayRenderOverviewTests
{
    private const int Commits = 3000;
    private const int BisectEvery = 3;
    private static readonly int[] Steps = [200, 500, 1200, 2500];
    private readonly WpfAppFixture wpf;

    public HistoryGlobalReplayRenderOverviewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task A_forward_step_marks_only_the_new_rows_and_draws_the_runs_of_a_fresh_count() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(Commits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        HistoryGlobalBounds bounds = layout.GetBounds();
        double bucket = HistoryGlobalLod.For(OverviewZoom).OverviewBucketWidth;
        var accumulator = new HistoryGlobalOverviewAccumulator();
        var grown = new HistoryGlobalDrawList();
        var fresh = new HistoryGlobalDrawList();
        int previous = 0;

        foreach (int count in Steps.Append(plan.Count))
        {
            layout.QueryOverview(bounds.Left, bounds.Right, bucket, Showing(plan, count), accumulator, grown);
            layout.QueryOverview(bounds.Left, bounds.Right, bucket, Showing(plan, count), fresh);

            Assert.Equal(fresh.Runs.ToArray().Order(RunOrder.Instance), grown.Runs.ToArray().Order(RunOrder.Instance));

            if (previous > 0)
            {
                Assert.Equal(count - previous, accumulator.LastRowsTouched);
            }

            previous = count;
        }

        layout.QueryOverview(bounds.Left, bounds.Right, bucket, Showing(plan, Steps[0]), accumulator, grown);
        layout.QueryOverview(bounds.Left, bounds.Right, bucket, Showing(plan, Steps[0]), fresh);
        Assert.Equal(fresh.Runs.ToArray().Order(RunOrder.Instance), grown.Runs.ToArray().Order(RunOrder.Instance));

        layout.QueryOverview(bounds.Left, bounds.Right, bucket, Showing(plan, Steps[0] + 100), accumulator, grown);
        Assert.Equal(100, accumulator.LastRowsTouched);
    });

    [Fact]
    public Task A_new_plan_or_another_chunk_counts_the_rows_of_the_range_again() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(Commits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        HistoryGlobalReplayPlan other = PlanOf(layout);
        HistoryGlobalBounds bounds = layout.GetBounds();
        double bucket = HistoryGlobalLod.For(OverviewZoom).OverviewBucketWidth;
        double middle = (bounds.Left + bounds.Right) / 2;
        var accumulator = new HistoryGlobalOverviewAccumulator();
        var list = new HistoryGlobalDrawList();
        var fresh = new HistoryGlobalDrawList();
        layout.QueryOverview(bounds.Left, bounds.Right, bucket, Showing(plan, Steps[1]), accumulator, list);

        layout.QueryOverview(bounds.Left, bounds.Right, bucket, Showing(other, Steps[2]), accumulator, list);
        Assert.True(accumulator.LastRowsTouched >= Steps[2], $"A new plan touched {accumulator.LastRowsTouched} rows.");

        layout.QueryOverview(bounds.Left, middle, bucket, Showing(other, Steps[2] + 10), accumulator, list);
        layout.QueryOverview(bounds.Left, middle, bucket, Showing(other, Steps[2] + 10), fresh);
        Assert.Equal(fresh.Runs.ToArray().Order(RunOrder.Instance), list.Runs.ToArray().Order(RunOrder.Instance));
    });

    [Fact]
    public Task Bisect_marks_and_dimming_show_in_a_replay_overview_for_revealed_rows_only() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(Commits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        ApplyBisect(layout);
        HistoryGlobalBounds bounds = layout.GetBounds();
        double bucket = HistoryGlobalLod.For(OverviewZoom).OverviewBucketWidth;
        layout.TryGetPosition(plan.RowAt(plan.Count / 2), out double frontierX, out _);
        var none = new HistoryGlobalDrawList();
        var half = new HistoryGlobalDrawList();
        var everything = new HistoryGlobalDrawList();
        var plain = new HistoryGlobalDrawList();

        layout.QueryOverview(bounds.Left, bounds.Right, bucket, Showing(plan, 1), none);
        layout.QueryOverview(bounds.Left, bounds.Right, bucket, Showing(plan, plan.Count / 2), half);
        layout.QueryOverview(bounds.Left, bounds.Right, bucket, Showing(plan, plan.Count), everything);
        layout.QueryOverview(bounds.Left, bounds.Right, bucket, plain);

        HistoryGlobalRunDraw[] inHalf = BisectRuns(half);
        Assert.True(half.IsBisecting && everything.IsBisecting, "A replay should keep fading the rows outside the bisect range.");
        Assert.False(half.IsSearching);
        Assert.Empty(BisectRuns(none));
        Assert.NotEmpty(inHalf);
        Assert.All(inHalf, run => Assert.True(run.X1 <= frontierX + (2 * bucket), $"A bisect run reaches x {run.X1} past the frontier {frontierX}."));
        Assert.Equal(BisectRuns(plain).Order(RunOrder.Instance), BisectRuns(everything).Order(RunOrder.Instance));
    });

    [Theory]
    [InlineData(OverviewZoom)]
    [InlineData(PlainZoom)]
    public Task A_replay_that_shows_everything_draws_the_bisect_range_as_the_full_map_does(double zoom) => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(Commits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        ApplyBisect(layout);
        HistoryGlobalCamera camera = CameraOver(layout, ViewportWidth, ViewportHeight);
        HistoryGlobalBounds bounds = layout.GetBounds();
        camera.CenterOn((bounds.Left + bounds.Right) / 2, bounds.Height / 2, zoom);

        string[] full = Record(NewBuilder().Build(layout, camera, Dpi, false)).Signature.ToArray();
        string[] replay = Record(NewBuilder().Build(layout, camera, Dpi, false, Showing(plan, plan.Count))).Signature.ToArray();

        Assert.NotEmpty(full);
        Assert.Equal(full, replay);
    });

    private static HistoryGlobalRunDraw[] BisectRuns(HistoryGlobalDrawList list)
    {
        return [.. list.Runs.ToArray().Where(run => run.Flags.HasFlag(HistoryGlobalNodeFlags.InBisect))];
    }

    private static void ApplyBisect(HistoryGlobalLayout layout)
    {
        HashSet<GitObjectId> range = [.. Enumerable.Range(0, layout.RowCount).Where(row => row % BisectEvery == 0).Select(layout.IdOf)];
        layout.ApplyBisect(id => range.Contains(id), id => BisectMark.None);
    }

    private sealed class RunOrder : IComparer<HistoryGlobalRunDraw>
    {
        public static RunOrder Instance { get; } = new();

        public int Compare(HistoryGlobalRunDraw first, HistoryGlobalRunDraw second)
        {
            int byLane = first.Y.CompareTo(second.Y);
            return byLane != 0 ? byLane : first.X0.CompareTo(second.X0);
        }
    }
}
