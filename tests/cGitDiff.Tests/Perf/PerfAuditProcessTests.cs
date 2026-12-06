using cGitDiff.Changes;
using cGitDiff.Core.Git;
using cGitDiff.History;
using cGitDiff.Tests.App;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Perf;

/// <summary>Opening History and Global, picking a commit and opening Changes starts a handful of git processes, however many commits, branches or files the repository has.</summary>
[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class PerfAuditProcessTests
{
    private const int HistoryProcessLimit = 24;
    private const int ChangesProcessLimit = 12;
    private const int ProcessSlack = 2;
    private const int ChangedFileCount = 3000;
    private const int SettleMilliseconds = 500;
    private const int PollMilliseconds = 20;
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(30);

    private readonly WpfAppFixture wpf;
    private readonly HugeRepoFixture huge;
    private readonly ITestOutputHelper output;

    public PerfAuditProcessTests(WpfAppFixture wpf, HugeRepoFixture huge, ITestOutputHelper output)
    {
        this.wpf = wpf;
        this.huge = huge;
        this.output = output;
    }

    [Fact]
    public async Task Opening_History_and_Global_and_picking_a_commit_starts_no_more_processes_on_100k_commits_than_on_two()
    {
        using TempRepo tiny = TempRepo.Init();
        tiny.CommitFile("a.txt", "one" + Environment.NewLine, "first");
        tiny.CommitFile("a.txt", "two" + Environment.NewLine, "second");

        Dictionary<string, int> small = Count(await RunHistoryScenarioAsync(tiny.Path));
        Dictionary<string, int> large = Count(await RunHistoryScenarioAsync(huge.RepoPath));

        output.WriteLine($"History scenario, 2 commits: {Describe(small)}");
        output.WriteLine($"History scenario, 104,002 commits, 89 branches, 1,257 tags: {Describe(large)}");
        Assert.True(large.Values.Sum() <= small.Values.Sum() + ProcessSlack, "The big repository started more processes than the tiny one.");
        Assert.True(large.Values.Sum() <= HistoryProcessLimit, $"The scenario started {large.Values.Sum()} git processes, limit is {HistoryProcessLimit}.");
    }

    [Fact]
    public async Task Opening_Changes_on_three_thousand_changed_files_starts_no_process_per_file()
    {
        using TempRepo few = ChangedRepo(3);
        using TempRepo many = ChangedRepo(ChangedFileCount);

        Dictionary<string, int> small = Count(await RunChangesScenarioAsync(few.Path));
        Dictionary<string, int> large = Count(await RunChangesScenarioAsync(many.Path));

        output.WriteLine($"Changes scenario, 3 files: {Describe(small)}");
        output.WriteLine($"Changes scenario, {ChangedFileCount} files: {Describe(large)}");
        Assert.True(large.Values.Sum() <= small.Values.Sum() + ProcessSlack, "The big status started more processes than the small one.");
        Assert.True(large.Values.Sum() <= ChangesProcessLimit, $"The scenario started {large.Values.Sum()} git processes, limit is {ChangesProcessLimit}.");
    }

    private static TempRepo ChangedRepo(int files)
    {
        TempRepo repo = TempRepo.Init();

        for (int index = 0; index < files; index++)
        {
            repo.Write($"src/f{index % 50}/file{index}.txt", "one" + Environment.NewLine);
        }

        repo.Commit("add files");

        for (int index = 0; index < files; index++)
        {
            repo.Write($"src/f{index % 50}/file{index}.txt", "two" + Environment.NewLine);
        }

        return repo;
    }

    private async Task<IReadOnlyList<GitCommandLogEntry>> RunHistoryScenarioAsync(string repositoryPath)
    {
        return await RunAsync(repositoryPath, async session =>
        {
            var history = session.Create<HistoryViewModel>();
            await history.ActivateAsync(null, CancellationToken.None);
            history.ViewKind = HistoryViewKind.Graph;
            await WaitAsync(() => history.Rows.Count > history.Rows.LeadingRows);
            history.SelectRow((HistoryRowViewModel)history.Rows[history.Rows.LeadingRows]!);
            await WaitAsync(() => history.Details.Title.Length > 0);
            await Task.Delay(SettleMilliseconds);
            history.Dispose();
        });
    }

    private async Task<IReadOnlyList<GitCommandLogEntry>> RunChangesScenarioAsync(string repositoryPath)
    {
        return await RunAsync(repositoryPath, async session =>
        {
            var changes = session.Create<ChangesViewModel>();
            await changes.ActivateAsync(null, CancellationToken.None);
            await changes.PendingMarks;
            await WaitAsync(() => changes.DiffHost.Diff.Source is not null);
            await Task.Delay(SettleMilliseconds);
            changes.Dispose();
        });
    }

    private async Task<IReadOnlyList<GitCommandLogEntry>> RunAsync(string repositoryPath, Func<PerfAppSession, Task> scenario)
    {
        PerfAppSession session = await wpf.RunTaskAsync(() => PerfAppSession.OpenAsync(repositoryPath));

        try
        {
            await wpf.RunTaskAsync(async () =>
            {
                session.Log.Clear();
                await scenario(session);
                return 0;
            });

            return session.Log.Entries;
        }
        finally
        {
            await wpf.RunAsync(session.Dispose);
        }
    }

    private static Dictionary<string, int> Count(IReadOnlyList<GitCommandLogEntry> entries)
    {
        return entries.GroupBy(entry => entry.Args.Count > 0 ? entry.Args[0] : "?").ToDictionary(group => group.Key, group => group.Count());
    }

    private static string Describe(Dictionary<string, int> counts)
    {
        return string.Join(", ", counts.OrderByDescending(pair => pair.Value).Select(pair => $"{pair.Value} x {pair.Key}")) + $" (total {counts.Values.Sum()})";
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        DateTime limit = DateTime.UtcNow + WaitLimit;

        while (!condition())
        {
            Assert.True(DateTime.UtcNow < limit, "The scenario did not reach its state in time.");
            await Task.Delay(PollMilliseconds);
        }
    }
}
