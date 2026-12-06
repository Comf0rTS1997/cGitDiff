using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Lfs;

public sealed class LfsMarkProviderTests : IDisposable
{
    private const string LfsAttributes = "*.bin filter=lfs diff=lfs merge=lfs -text\n";
    private const int PathCount = 1000;

    private readonly GitTestContext context = new();
    private readonly TempRepo repo;
    private readonly LfsFakeClock clock = new();
    private readonly LfsFakeLockReader reader;
    private readonly LfsLockCache cache;
    private readonly LfsMarkMemory memory = new();
    private readonly LfsMarkProvider provider;

    public LfsMarkProviderTests()
    {
        repo = TempRepo.Init(context);
        reader = new LfsFakeLockReader(clock);
        cache = new LfsLockCache(reader, clock);
        provider = new LfsMarkProvider(context.Clients, cache, memory, new LfsUsageProbe(context.Clients));
        repo.Write(".gitattributes", LfsAttributes).CommitFile("seed.txt", "seed\n", "seed");
    }

    public void Dispose()
    {
        cache.Dispose();
        repo.Dispose();
    }

    [Fact]
    public async Task Marks_for_a_thousand_paths_take_one_check_attr_call()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);
        string[] paths = [.. Enumerable.Range(0, PathCount).Select(index => index % 2 == 0 ? $"dir/file{index}.bin" : $"dir/file{index}.txt")];
        int before = CountCheckAttrCalls();

        IReadOnlyDictionary<string, LfsMark> marks = await provider.GetMarksAsync(repoContext, paths, CancellationToken.None);

        Assert.Equal(1, CountCheckAttrCalls() - before);
        Assert.Equal(PathCount / 2, marks.Count);
        Assert.All(marks, pair => Assert.True(pair.Value.IsTracked));
        Assert.True(marks.ContainsKey("dir/file0.bin"));
        Assert.False(marks.ContainsKey("dir/file1.txt"));
    }

    [Fact]
    public async Task Marks_of_nothing_run_no_process()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);
        int before = context.Log.Entries.Count;

        IReadOnlyDictionary<string, LfsMark> marks = await provider.GetMarksAsync(repoContext, [], CancellationToken.None);

        Assert.Empty(marks);
        Assert.Equal(before, context.Log.Entries.Count);
    }

    [Fact]
    public async Task Untracked_paths_never_wake_the_lock_fetch()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);

        await provider.GetMarksAsync(repoContext, ["a.txt", "b.md"], CancellationToken.None);
        await Task.Delay(50);

        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task Tracked_paths_wake_the_fetch_and_the_next_request_carries_the_lock()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);
        reader.Locks = [new LfsLock("1", "art/logo.bin", "Alice", false, null), new LfsLock("2", "art/mine.bin", "me", true, null)];
        string[] paths = ["art/logo.bin", "art/mine.bin", "art/free.bin", "notes.txt"];
        var changed = new TaskCompletionSource();
        cache.Changed += (_, _) => changed.TrySetResult();
        reader.Gate = new TaskCompletionSource();

        IReadOnlyDictionary<string, LfsMark> first = await provider.GetMarksAsync(repoContext, paths, CancellationToken.None);
        reader.Gate.SetResult();
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        IReadOnlyDictionary<string, LfsMark> second = await provider.GetMarksAsync(repoContext, paths, CancellationToken.None);

        Assert.All(first.Values, mark => Assert.False(mark.IsLocked));
        Assert.Equal(new LfsMark(true, "Alice", false), second["art/logo.bin"]);
        Assert.Equal(new LfsMark(true, "me", true), second["art/mine.bin"]);
        Assert.Equal(new LfsMark(true, null, false), second["art/free.bin"]);
        Assert.False(second.ContainsKey("notes.txt"));
        Assert.Equal(1, reader.Calls);
    }

    [Fact]
    public async Task A_lock_on_a_path_that_is_not_tracked_still_shows()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);
        reader.Locks = [new LfsLock("1", "odd.dat", "Alice", false, null)];
        await cache.RefreshAsync(repoContext, CancellationToken.None);

        IReadOnlyDictionary<string, LfsMark> marks = await provider.GetMarksAsync(repoContext, ["odd.dat"], CancellationToken.None);

        Assert.Equal(new LfsMark(false, "Alice", false), marks["odd.dat"]);
    }

    [Fact]
    public async Task Memory_answers_for_requested_paths_and_forgets_nothing_else()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);

        await provider.GetMarksAsync(repoContext, ["a.bin", "b.txt"], CancellationToken.None);

        Assert.True(memory.TryGetKnown(repoContext, "a.bin", out LfsMark? tracked));
        Assert.True(tracked?.IsTracked);
        Assert.True(memory.TryGetKnown(repoContext, "b.txt", out LfsMark? plain));
        Assert.Null(plain);
        Assert.False(memory.TryGetKnown(repoContext, "never-asked.bin", out _));
    }

    [Fact]
    public async Task A_path_that_stopped_matching_is_remembered_as_plain()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);
        await provider.GetMarksAsync(repoContext, ["a.bin"], CancellationToken.None);
        repo.Write(".gitattributes", string.Empty);

        await provider.GetMarksAsync(repoContext, ["a.bin"], CancellationToken.None);

        Assert.True(memory.TryGetKnown(repoContext, "a.bin", out LfsMark? mark));
        Assert.Null(mark);
    }

    [Fact]
    public async Task Memory_resets_when_a_repository_outgrows_its_cap()
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);
        var empty = new Dictionary<string, LfsMark>();
        memory.Record(repoContext, ["first.bin"], empty);

        memory.Record(repoContext, [.. Enumerable.Range(0, LfsMarkMemory.MaxPathsPerRepo).Select(index => $"p{index}")], empty);

        Assert.False(memory.TryGetKnown(repoContext, "first.bin", out _));
        Assert.True(memory.TryGetKnown(repoContext, "p5", out _));
    }

    private int CountCheckAttrCalls()
    {
        return context.Log.Entries.Count(entry => entry.Args.Count > 0 && entry.Args[0] == "check-attr" && entry.WorkingDirectory == repo.Path);
    }
}
