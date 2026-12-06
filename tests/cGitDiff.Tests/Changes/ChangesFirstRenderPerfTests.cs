using System.Diagnostics;
using cGitDiff.Changes;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Status;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Changes;

/// <summary>The app work between a 20,000-file status and the list on screen, with the LFS marks still pending, stays in the P4 spirit.</summary>
[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class ChangesFirstRenderPerfTests
{
    private const int EntryCount = 20_000;
    private const int FolderCount = 400;
    private const int StagedEvery = 3;
    private const int LfsEvery = 4;
    private const string FilterText = "module7";
    private static readonly TimeSpan FirstRenderLimit = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan KeystrokeLimit = TimeSpan.FromMilliseconds(100);

    private readonly ITestOutputHelper output;

    public ChangesFirstRenderPerfTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public async Task The_list_of_twenty_thousand_files_is_shown_without_waiting_for_the_lfs_marks()
    {
        PerfResult result = await PerfMeasure.MeasureAsync("Changes first list, 20,000 files, marks pending", () => FirstRenderAsync());

        PerfMeasure.AssertWithin(result, FirstRenderLimit, output);
    }

    [Fact]
    public async Task Typing_in_the_filter_box_rebuilds_the_twenty_thousand_rows_within_a_keystroke_budget()
    {
        using var host = new ChangesTestHost();
        host.Status.Status = BigStatus();
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        await vm.PendingMarks;

        PerfResult result = PerfMeasure.Measure("Changes filter keystroke, 20,000 files", () =>
        {
            vm.Filter = vm.Filter.Length == 0 ? FilterText : string.Empty;
        });

        PerfMeasure.AssertWithin(result, KeystrokeLimit, output);
    }

    [Fact]
    public async Task The_marks_arriving_late_update_twenty_thousand_rows_in_place_within_the_budget()
    {
        using var host = new ChangesTestHost();
        host.Status.Status = BigStatus();
        host.Lfs.Gate = new TaskCompletionSource();

        for (int index = 0; index < EntryCount; index += LfsEvery)
        {
            host.Lfs.Marks[PathOf(index)] = new LfsMark(true, null, false);
        }

        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        ChangesListItem[] before = [.. vm.Items];

        long start = Stopwatch.GetTimestamp();
        host.Lfs.Gate.SetResult();
        await vm.PendingMarks;
        TimeSpan elapsed = Stopwatch.GetElapsedTime(start);

        output.WriteLine($"Marks applied in place to {before.Length} rows: {elapsed.TotalMilliseconds:F1} ms (limit {FirstRenderLimit.TotalMilliseconds:F0} ms)");
        Assert.True(elapsed <= FirstRenderLimit, $"Applying the marks took {elapsed.TotalMilliseconds:F1} ms.");
        Assert.Equal(before, vm.Items);
        Assert.Contains(vm.Items.OfType<ChangesFileItem>(), file => file.IsLfs);
    }

    private static async Task FirstRenderAsync()
    {
        using var host = new ChangesTestHost();
        host.Status.Status = BigStatus();
        host.Lfs.Gate = new TaskCompletionSource();
        ChangesViewModel vm = host.CreateViewModel();

        await vm.ActivateAsync(null, CancellationToken.None);

        Assert.True(vm.Items.Count > EntryCount);
        Assert.False(vm.PendingMarks.IsCompleted);
        host.Lfs.Gate.SetResult();
        await vm.PendingMarks;
    }

    private static string PathOf(int index)
    {
        return $"src/module{index % FolderCount}/file{index}{(index % LfsEvery == 0 ? ".bin" : ".cs")}";
    }

    private static StatusWorkingTree BigStatus()
    {
        StatusEntry[] entries = [.. Enumerable.Range(0, EntryCount).Select(index => index % StagedEvery == 0 ? ChangesEntries.Staged(PathOf(index)) : ChangesEntries.Unstaged(PathOf(index)))];
        return ChangesEntries.Status("main", entries);
    }
}
