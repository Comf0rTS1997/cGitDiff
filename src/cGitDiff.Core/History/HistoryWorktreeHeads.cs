using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.History;

/// <summary>Finds the detached HEADs of the other worktrees by reading their HEAD files, which costs no git process.</summary>
internal static class HistoryWorktreeHeads
{
    private const string WorktreesFolder = "worktrees";
    private const string HeadFile = "HEAD";

    public static async Task<IReadOnlyList<GitObjectId>> ReadDetachedAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        var heads = new HashSet<GitObjectId>();
        string worktreesRoot = Path.Combine(repo.CommonDir, WorktreesFolder);

        if (Directory.Exists(worktreesRoot))
        {
            foreach (string folder in Directory.EnumerateDirectories(worktreesRoot))
            {
                await AddHeadAsync(heads, Path.Combine(folder, HeadFile), cancellationToken).ConfigureAwait(false);
            }
        }

        if (!string.Equals(repo.GitDir, repo.CommonDir, StringComparison.OrdinalIgnoreCase))
        {
            await AddHeadAsync(heads, Path.Combine(repo.CommonDir, HeadFile), cancellationToken).ConfigureAwait(false);
        }

        return [.. heads];
    }

    private static async Task AddHeadAsync(HashSet<GitObjectId> heads, string headFile, CancellationToken cancellationToken)
    {
        string? text = await RepoFiles.ReadTrimmedAsync(headFile, cancellationToken).ConfigureAwait(false);

        if (text is not null && GitObjectId.TryParse(text, out GitObjectId id))
        {
            heads.Add(id);
        }
    }
}
