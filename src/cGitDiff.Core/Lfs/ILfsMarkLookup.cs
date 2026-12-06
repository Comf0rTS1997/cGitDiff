using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Lfs;

/// <summary>Answers from memory, for menus that cannot wait: what the last mark request found for a path.</summary>
public interface ILfsMarkLookup
{
    /// <summary>True when a recent request covered the path; the mark is null for a path that is neither tracked nor locked.</summary>
    bool TryGetKnown(RepoContext repo, string path, out LfsMark? mark);
}
