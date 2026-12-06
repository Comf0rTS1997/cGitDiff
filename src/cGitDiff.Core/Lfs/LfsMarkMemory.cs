using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Lfs;

/// <summary>Remembers what the latest mark requests found, per repository, so menus can answer without git.</summary>
internal sealed class LfsMarkMemory : ILfsMarkLookup
{
    public const int MaxPathsPerRepo = 100_000;

    private readonly object gate = new();
    private readonly Dictionary<string, Dictionary<string, LfsMark?>> byRepo = new(StringComparer.OrdinalIgnoreCase);

    public void Record(RepoContext repo, IReadOnlyList<string> paths, IReadOnlyDictionary<string, LfsMark> marks)
    {
        lock (gate)
        {
            if (!byRepo.TryGetValue(repo.CommonDir, out Dictionary<string, LfsMark?>? known) || known.Count + paths.Count > MaxPathsPerRepo)
            {
                known = new Dictionary<string, LfsMark?>(StringComparer.Ordinal);
                byRepo[repo.CommonDir] = known;
            }

            foreach (string path in paths)
            {
                known[path] = marks.GetValueOrDefault(path);
            }
        }
    }

    public bool TryGetKnown(RepoContext repo, string path, out LfsMark? mark)
    {
        lock (gate)
        {
            mark = null;
            return byRepo.TryGetValue(repo.CommonDir, out Dictionary<string, LfsMark?>? known) && known.TryGetValue(path, out mark);
        }
    }
}
