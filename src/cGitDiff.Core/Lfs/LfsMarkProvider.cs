using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Lfs;

/// <summary>Marks paths with one check-attr call, skipped in a repository that uses no LFS, plus the cached locks, so a status refresh never waits on the LFS server.</summary>
internal sealed class LfsMarkProvider : ILfsMarkProvider
{
    private static readonly IReadOnlyDictionary<string, LfsMark> NoMarks = new Dictionary<string, LfsMark>();

    private readonly IGitClientFactory clients;
    private readonly LfsLockCache locks;
    private readonly LfsMarkMemory memory;
    private readonly LfsUsageProbe usage;

    public LfsMarkProvider(IGitClientFactory clients, LfsLockCache locks, LfsMarkMemory memory, LfsUsageProbe usage)
    {
        this.clients = clients;
        this.locks = locks;
        this.memory = memory;
        this.usage = usage;
    }

    public async Task<IReadOnlyDictionary<string, LfsMark>> GetMarksAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        if (paths.Count == 0)
        {
            return NoMarks;
        }

        bool usesLfs = await usage.UsesLfsAsync(repo, cancellationToken).ConfigureAwait(false);
        HashSet<string> tracked = usesLfs ? await ReadTrackedAsync(repo, paths, cancellationToken).ConfigureAwait(false) : [];

        if (tracked.Count > 0)
        {
            locks.WarmIfStale(repo);
        }

        LfsLockSnapshot? snapshot = locks.Peek(repo);
        Dictionary<string, LfsMark> marks = BuildMarks(paths, tracked, snapshot);
        memory.Record(repo, paths, marks);
        return marks;
    }

    private static Dictionary<string, LfsMark> BuildMarks(IReadOnlyList<string> paths, HashSet<string> tracked, LfsLockSnapshot? snapshot)
    {
        var marks = new Dictionary<string, LfsMark>(StringComparer.Ordinal);

        foreach (string path in paths)
        {
            LfsLock? held = snapshot?.Find(path);
            bool isTracked = tracked.Contains(path);

            if (isTracked || held is not null)
            {
                marks[path] = new LfsMark(isTracked, held?.Owner, held?.IsMine ?? false);
            }
        }

        return marks;
    }

    private async Task<HashSet<string>> ReadTrackedAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("check-attr", "-z", "--stdin", "filter") with { Stdin = LfsAttributeParser.BuildInput(paths) };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return LfsAttributeParser.ParseTracked(result.StdoutText);
    }
}
