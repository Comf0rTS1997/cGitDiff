using cGitDiff.Core.Bisect;
using cGitDiff.Core.Repo;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Bisect;

/// <summary>Reading a bisect over the whole 100,000-commit history must stay cheap, since it runs after every mark.</summary>
[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class BisectPerfTests : IDisposable
{
    private static readonly TimeSpan ReadLimit = TimeSpan.FromMilliseconds(1500);

    private readonly HugeRepoFixture fixture;
    private readonly ITestOutputHelper output;
    private readonly string folder = TempDirectory.Create("bisect-perf");

    public BisectPerfTests(HugeRepoFixture fixture, ITestOutputHelper output)
    {
        this.fixture = fixture;
        this.output = output;
    }

    public void Dispose()
    {
        TempDirectory.Delete(folder);
    }

    [Fact]
    public async Task Reading_a_bisect_over_the_whole_history_stays_within_the_limit()
    {
        BisectTestServices bisect = BisectTestServices.Create();
        string clone = await CloneFixtureAsync();
        RepoContext repo = await bisect.Context.OpenAsync(clone);
        GitObjectId root = GitObjectId.Parse(Git(clone, "rev-list", "--max-parents=0", "HEAD").Split('\n')[0].Trim());
        GitObjectId head = GitObjectId.Parse(Git(clone, "rev-parse", "HEAD"));

        BisectState started = await bisect.Service.StartAsync(repo, root, head, CancellationToken.None);
        PerfResult result = await PerfMeasure.MeasureAsync("Bisect read over the whole history", () => bisect.Service.ReadAsync(repo, CancellationToken.None));

        output.WriteLine($"candidates {started.Candidates.Count}, left {started.Left}, right {started.Right}");
        Assert.True(started.Candidates.Count > 100_000 / 2);
        PerfMeasure.AssertWithin(result, ReadLimit, output);
        await bisect.Service.EndAsync(repo, CancellationToken.None);
    }

    private async Task<string> CloneFixtureAsync()
    {
        string target = Path.Combine(folder, "clone");
        GitRequest request = GitRequest.Write(folder, "clone", "--local", "--no-checkout", fixture.RepoPath, target);
        GitResult result = await GitTestContext.Shared.Runner.ExecuteAsync(request, CancellationToken.None);
        Assert.True(result.ExitCode == 0, result.Stderr);
        return target;
    }

    private static string Git(string directory, params string[] args)
    {
        GitResult result = TestAsync.Run(GitTestContext.Shared.Runner.ExecuteAsync(GitRequest.Read(directory, args), CancellationToken.None));
        Assert.True(result.ExitCode == 0, result.Stderr);
        return result.StdoutText.TrimEnd('\n', '\r');
    }
}
