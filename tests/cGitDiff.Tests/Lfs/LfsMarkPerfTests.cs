using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Lfs;

/// <summary>Marks for a status of the size of P4 (20,000 entries) must stay one process and a few hundred milliseconds.</summary>
[Trait("Category", "Perf")]
[Collection(PerfCollection.Name)]
public sealed class LfsMarkPerfTests : IDisposable
{
    private const int PathCount = 20_000;
    private static readonly TimeSpan MarksLimit = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan ParseLimit = TimeSpan.FromMilliseconds(100);

    private readonly ITestOutputHelper output;
    private readonly GitTestContext context = new();
    private readonly TempRepo repo;

    public LfsMarkPerfTests(ITestOutputHelper output)
    {
        this.output = output;
        repo = TempRepo.Init(context);
        repo.Write(".gitattributes", "*.bin filter=lfs diff=lfs merge=lfs -text\n").CommitFile("seed.txt", "seed\n", "seed");
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Marks_for_twenty_thousand_paths_take_one_check_attr_call_within_the_limit()
    {
        var clock = new LfsFakeClock();
        using var cache = new LfsLockCache(new LfsFakeLockReader(clock), clock);
        var provider = new LfsMarkProvider(context.Clients, cache, new LfsMarkMemory(), new LfsUsageProbe(context.Clients));
        RepoContext repoContext = await context.OpenAsync(repo.Path);
        string[] paths = [.. Enumerable.Range(0, PathCount).Select(index => $"src/module{index % 100}/file{index}{(index % 4 == 0 ? ".bin" : ".cs")}")];
        int before = context.Log.Entries.Count(entry => entry.Args.Count > 0 && entry.Args[0] == "check-attr");

        PerfResult result = await PerfMeasure.MeasureAsync("LFS marks for 20,000 paths", () => provider.GetMarksAsync(repoContext, paths, CancellationToken.None));

        PerfMeasure.AssertWithin(result, MarksLimit, output);
        int calls = context.Log.Entries.Count(entry => entry.Args.Count > 0 && entry.Args[0] == "check-attr") - before;
        Assert.Equal(PerfMeasure.WarmupRuns + PerfMeasure.MeasuredRuns, calls);
    }

    [Fact]
    public void Reading_the_check_attr_output_of_twenty_thousand_paths_is_fast()
    {
        string output20k = string.Concat(Enumerable.Range(0, PathCount).Select(index => $"src/file{index}.bin\0filter\0{(index % 4 == 0 ? "lfs" : "unspecified")}\0"));

        PerfResult result = PerfMeasure.Measure("Parse 20,000 check-attr results", () => LfsAttributeParser.ParseTracked(output20k));

        PerfMeasure.AssertWithin(result, ParseLimit, output);
    }
}
