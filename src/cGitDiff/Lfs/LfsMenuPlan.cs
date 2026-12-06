using System.IO;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;

namespace cGitDiff.Lfs;

/// <summary>Which LFS menu entries make sense for a set of files, decided from what the last mark requests found.</summary>
public sealed record LfsMenuPlan(
    IReadOnlyList<string> Lockable,
    IReadOnlyList<string> LockedByMe,
    IReadOnlyList<LfsLockTarget> LockedByOthers,
    IReadOnlyList<string> UntrackedExtensions)
{
    private const char FolderMark = '/';

    public bool IsEmpty => Lockable.Count == 0 && LockedByMe.Count == 0 && LockedByOthers.Count == 0 && UntrackedExtensions.Count == 0;

    public static LfsMenuPlan For(RepoContext repo, IReadOnlyList<string> paths, ILfsMarkLookup lookup)
    {
        var lockable = new List<string>();
        var mine = new List<string>();
        var others = new List<LfsLockTarget>();
        var extensions = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in paths.Where(path => !path.EndsWith(FolderMark)))
        {
            lookup.TryGetKnown(repo, path, out var mark);

            if (mark is { IsTracked: true })
            {
                Classify(path, mark, lockable, mine, others);
                continue;
            }

            if (mark?.IsLocked == true)
            {
                Classify(path, mark, lockable, mine, others);
            }

            AddExtension(path, extensions);
        }

        return new LfsMenuPlan(lockable, mine, others, [.. extensions]);
    }

    private static void Classify(string path, LfsMark mark, List<string> lockable, List<string> mine, List<LfsLockTarget> others)
    {
        if (!mark.IsLocked)
        {
            lockable.Add(path);
        }
        else if (mark.IsLockedByMe)
        {
            mine.Add(path);
        }
        else
        {
            others.Add(new LfsLockTarget(path, mark.LockOwner ?? string.Empty));
        }
    }

    private static void AddExtension(string path, SortedSet<string> extensions)
    {
        var extension = Path.GetExtension(path);

        if (extension.Length > 1 && extension != Path.GetFileName(path))
        {
            extensions.Add(extension);
        }
    }
}
