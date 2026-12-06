using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Lfs;

public sealed class LfsUsageProbeTests : IDisposable
{
    private const string LfsAttributes = "*.bin filter=lfs diff=lfs merge=lfs -text\n";
    private const string PlainAttributes = "* text=auto\n";

    private readonly GitTestContext context = new();
    private readonly TempRepo repo;
    private readonly LfsFakeClock clock = new();
    private readonly LfsLockCache cache;
    private readonly LfsMarkProvider provider;

    public LfsUsageProbeTests()
    {
        repo = TempRepo.Init(context);
        cache = new LfsLockCache(new LfsFakeLockReader(clock), clock);
        provider = new LfsMarkProvider(context.Clients, cache, new LfsMarkMemory(), new LfsUsageProbe(context.Clients));
    }

    public void Dispose()
    {
        cache.Dispose();
        repo.Dispose();
    }

    [Fact]
    public async Task A_repository_without_any_attributes_file_runs_no_check_attr()
    {
        repo.CommitFile("seed.txt", "seed\n", "seed");

        IReadOnlyDictionary<string, LfsMark> marks = await MarksAsync("a.bin");

        Assert.Empty(marks);
        Assert.Equal(0, CheckAttrCalls());
    }

    [Fact]
    public async Task Attributes_that_never_name_lfs_run_no_check_attr_either()
    {
        repo.Write(".gitattributes", PlainAttributes).CommitFile("seed.txt", "seed\n", "seed");

        await MarksAsync("a.bin");

        Assert.Equal(0, CheckAttrCalls());
    }

    [Fact]
    public async Task The_root_attributes_file_naming_lfs_turns_the_check_on()
    {
        repo.Write(".gitattributes", LfsAttributes).CommitFile("seed.txt", "seed\n", "seed");

        IReadOnlyDictionary<string, LfsMark> marks = await MarksAsync("a.bin");

        Assert.True(marks["a.bin"].IsTracked);
        Assert.Equal(1, CheckAttrCalls());
    }

    [Fact]
    public async Task A_tracked_nested_attributes_file_turns_the_check_on()
    {
        repo.Write("art/.gitattributes", LfsAttributes).CommitFile("seed.txt", "seed\n", "seed");

        IReadOnlyDictionary<string, LfsMark> marks = await MarksAsync("art/a.bin");

        Assert.True(marks["art/a.bin"].IsTracked);
        Assert.Equal(1, CheckAttrCalls());
    }

    [Fact]
    public async Task The_info_attributes_file_turns_the_check_on()
    {
        repo.CommitFile("seed.txt", "seed\n", "seed");
        RepoContext repoContext = await context.OpenAsync(repo.Path);
        Directory.CreateDirectory(Path.Combine(repoContext.CommonDir, "info"));
        File.WriteAllText(Path.Combine(repoContext.CommonDir, "info", "attributes"), LfsAttributes);

        IReadOnlyDictionary<string, LfsMark> marks = await provider.GetMarksAsync(repoContext, ["a.bin"], CancellationToken.None);

        Assert.True(marks["a.bin"].IsTracked);
    }

    [Fact]
    public async Task Tracking_a_pattern_later_is_seen_on_the_next_request()
    {
        repo.CommitFile("seed.txt", "seed\n", "seed");
        await MarksAsync("a.bin");
        Assert.Equal(0, CheckAttrCalls());

        repo.Write(".gitattributes", LfsAttributes);
        IReadOnlyDictionary<string, LfsMark> marks = await MarksAsync("a.bin");

        Assert.True(marks["a.bin"].IsTracked);
        Assert.Equal(1, CheckAttrCalls());
    }

    private async Task<IReadOnlyDictionary<string, LfsMark>> MarksAsync(string path)
    {
        RepoContext repoContext = await context.OpenAsync(repo.Path);
        return await provider.GetMarksAsync(repoContext, [path], CancellationToken.None);
    }

    private int CheckAttrCalls()
    {
        return context.Log.Entries.Count(entry => entry.Args.Count > 0 && entry.Args[0] == "check-attr" && entry.WorkingDirectory == repo.Path);
    }
}
