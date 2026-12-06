using cGitDiff.Core.Blame;
using cGitDiff.Core.Repo;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Blame;

[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class BlamePerfTests : IDisposable
{
    private static readonly TimeSpan ParseLimit = TimeSpan.FromMilliseconds(300);

    private readonly ITestOutputHelper output;
    private readonly TempRepo repo = BlameBigFileRepo.Create();
    private readonly BlameTestKit kit = BlameTestKit.Create();

    public BlamePerfTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public void P7_the_incremental_output_of_a_10000_line_file_parses_within_the_limit()
    {
        GitResult blame = repo.TryGit("blame", "--porcelain", "--incremental", "--", BlameBigFileRepo.FilePath);
        Assert.Equal(0, blame.ExitCode);
        byte[] captured = blame.Stdout.ToArray();
        IReadOnlyList<BlameChunk> chunks = [];

        PerfResult result = PerfMeasure.Measure("P7 parse blame --porcelain --incremental, 10,000 lines", () => chunks = BlameIncrementalParser.ParseAll(captured));

        output.WriteLine($"{captured.Length / 1024} KiB of output, {chunks.Count} chunks, {chunks.Select(chunk => chunk.Commit.Id).Distinct().Count()} commits");
        Assert.Equal(BlameBigFileRepo.LineCount, chunks.Sum(chunk => chunk.LineCount));
        PerfMeasure.AssertWithin(result, ParseLimit, output);
    }

    [Fact]
    public async Task P7_streaming_the_blame_through_the_service_annotates_every_line()
    {
        RepoContext context = await kit.OpenAsync(repo);
        var map = new BlameLineMap(BlameBigFileRepo.LineCount);
        var request = new BlameRequest(BlameBigFileRepo.FilePath, "HEAD", BlameOptions.Standard);

        PerfResult result = await PerfMeasure.MeasureAsync("P7 blame stream end to end, 10,000 lines", async () =>
        {
            map = new BlameLineMap(BlameBigFileRepo.LineCount);

            await foreach (BlameBatch batch in kit.Blame.StreamAsync(context, request, CancellationToken.None))
            {
                map.Apply(batch.Chunks);
            }
        });

        Assert.True(map.IsComplete);
        PerfMeasure.AssertWithin(result, ParseLimit, output);
    }
}
