using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Perf;

/// <summary>Opening History and Global on 100,000 commits, switching scope twice and closing frees the stores, layouts and view models, so no singleton or event keeps them.</summary>
[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class PerfAuditMemoryTests
{
    private const long MemoryDeltaLimit = 30L * 1024 * 1024;
    private const int Cycles = 2;
    private const int CollectRounds = 3;
    private const int PollMilliseconds = 25;
    private const int IdleMilliseconds = 300;
    private const string SessionFieldName = "session";
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(60);

    private readonly WpfAppFixture wpf;
    private readonly HugeRepoFixture huge;
    private readonly ITestOutputHelper output;

    public PerfAuditMemoryTests(WpfAppFixture wpf, HugeRepoFixture huge, ITestOutputHelper output)
    {
        this.wpf = wpf;
        this.huge = huge;
        this.output = output;
    }

    [Fact]
    public async Task Closing_a_window_that_showed_100k_commits_in_both_views_frees_everything_it_loaded()
    {
        await OpenUseAndCloseAsync();
        long before = Collect();
        var survivors = new List<string>();

        for (int cycle = 0; cycle < Cycles; cycle++)
        {
            WeakReference[] references = await OpenUseAndCloseAsync();
            long after = Collect();
            string[] names = ["HistoryViewModel", "HistoryGlobalViewModel", "HistoryGlobalLayout", "HistoryCommitStore"];
            survivors.AddRange(references.Select((reference, index) => (reference, name: names[index])).Where(pair => pair.reference.IsAlive).Select(pair => $"{pair.name} (cycle {cycle})"));
            output.WriteLine($"cycle {cycle}: managed heap {Megabytes(after)} MB, before the first cycle {Megabytes(before)} MB, delta {Megabytes(after - before)} MB (limit {Megabytes(MemoryDeltaLimit)} MB)");
            Assert.True(after - before <= MemoryDeltaLimit, $"The heap grew {Megabytes(after - before)} MB after closing.");
        }

        Assert.True(survivors.Count == 0, "Still reachable after the window closed: " + string.Join(", ", survivors));
    }

    private async Task<WeakReference[]> OpenUseAndCloseAsync()
    {
        PerfAppSession session = await wpf.RunTaskAsync(() => PerfAppSession.OpenAsync(huge.RepoPath));
        HistoryViewModel history = await wpf.RunAsync(() => session.Create<HistoryViewModel>());
        await wpf.RunTaskAsync(() => UseAsync(history));
        WeakReference[] references = await wpf.RunAsync(() => Capture(history));
        await wpf.RunAsync(() =>
        {
            history.Dispose();
            session.Dispose();
        });

        await wpf.RunTaskAsync(async () =>
        {
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            return 0;
        });
        await Task.Delay(IdleMilliseconds);
        return references;
    }

    private async Task<int> UseAsync(HistoryViewModel history)
    {
        await history.ActivateAsync(null, CancellationToken.None);
        await WaitAsync(() => history.GlobalContent is HistoryGlobalViewModel { Layout.IsComplete: true });
        history.ViewKind = HistoryViewKind.Graph;
        await WaitAsync(() => history.Rows.Count > history.Rows.LeadingRows);
        history.Scope = HistoryScopeKind.AllRefs;
        await WaitAsync(() => history.Rows.Count > history.Rows.LeadingRows && !history.IsLoading);
        history.Scope = HistoryScopeKind.CurrentBranch;
        await WaitAsync(() => history.Rows.Count > history.Rows.LeadingRows && !history.IsLoading);
        return 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] Capture(HistoryViewModel history)
    {
        var global = (HistoryGlobalViewModel)history.GlobalContent!;
        object? loadSession = typeof(HistoryViewModel).GetField(SessionFieldName, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(history);
        HistoryCommitStore store = ((HistoryLoadSession)loadSession!).Store;
        return [new WeakReference(history), new WeakReference(global), new WeakReference(global.Layout), new WeakReference(store)];
    }

    private static long Collect()
    {
        for (int round = 0; round < CollectRounds; round++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
            GC.WaitForPendingFinalizers();
        }

        return GC.GetTotalMemory(true);
    }

    private static string Megabytes(long bytes)
    {
        return (bytes / (1024.0 * 1024.0)).ToString("F1");
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        DateTime limit = DateTime.UtcNow + WaitLimit;

        while (!condition())
        {
            Assert.True(DateTime.UtcNow < limit, "The page did not reach its state in time.");
            await Task.Delay(PollMilliseconds);
        }
    }
}
