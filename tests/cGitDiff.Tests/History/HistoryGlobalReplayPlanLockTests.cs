using cGitDiff.Core.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryGlobalReplayPlanLockTests
{
    private const int Slice = HistoryGlobalLayout.ReplaySliceRows;
    private const int Slices = 3;
    private static readonly TimeSpan WriterQueueTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public void The_build_reads_the_rows_in_slices_of_at_most_the_named_size_that_cover_every_row()
    {
        using HistoryGlobalLayout layout = HistoryGlobalReplayPlanFixture.LayoutOf(HistoryGlobalTestKit.Linear((Slices * Slice) - 1));
        var slices = new List<(int First, int End)>();
        layout.ReplaySliceStarted = (first, end) => slices.Add((first, end));

        HistoryGlobalReplayPlan.Build(layout, CancellationToken.None);

        Assert.Equal(Slices, slices.Count);
        Assert.All(slices, slice => Assert.InRange(slice.End - slice.First, 1, Slice));
        Assert.Equal(layout.RowCount, slices[0].End);
        Assert.Equal(0, slices[^1].First);

        for (int index = 1; index < slices.Count; index++)
        {
            Assert.Equal(slices[index - 1].First, slices[index].End);
        }
    }

    [Fact]
    public void A_cancel_is_noticed_before_the_next_slice()
    {
        using HistoryGlobalLayout layout = HistoryGlobalReplayPlanFixture.LayoutOf(HistoryGlobalTestKit.Linear(Slices * Slice));
        using var cancel = new CancellationTokenSource();
        int started = 0;
        layout.ReplaySliceStarted = (_, _) =>
        {
            started++;

            if (started == 2)
            {
                cancel.Cancel();
            }
        };

        Assert.Throws<OperationCanceledException>(() => HistoryGlobalReplayPlan.Build(layout, cancel.Token));

        Assert.Equal(2, started);
    }

    [Fact]
    public async Task A_writer_queued_during_a_slice_gets_the_lock_before_the_next_slice_starts()
    {
        IReadOnlyList<HistoryCommitHeader> headers = HistoryGlobalTestKit.Linear(Slices * Slice);
        using HistoryGlobalLayout layout = HistoryGlobalReplayPlanFixture.PumpedLayout(headers, []);
        long versionBefore = layout.Version;
        long versionAtThirdSlice = versionBefore;
        int started = 0;
        Task? writer = null;
        layout.ReplaySliceStarted = (_, _) =>
        {
            started++;

            if (started == 2)
            {
                writer = Task.Run(() => layout.SetUncommitted(HistoryGlobalReplayPlanFixture.Dirty));
                Assert.True(SpinWait.SpinUntil(() => layout.WaitingWriterCount > 0, WriterQueueTimeout), "The writer never queued for the lock.");
            }

            if (started == 3)
            {
                versionAtThirdSlice = layout.Version;
            }
        };

        HistoryGlobalReplayPlan plan = HistoryGlobalReplayPlan.Build(layout, CancellationToken.None);
        await writer!;

        Assert.True(versionAtThirdSlice > versionBefore, "The writer did not get in before the third slice.");
        Assert.True(layout.TryGetRow(HistoryGlobalIds.Uncommitted, out int uncommittedRow));
        Assert.Equal(layout.RowCount, plan.Count);
        Assert.Equal(plan.Count - 1, plan.RankOf(uncommittedRow));
    }
}
