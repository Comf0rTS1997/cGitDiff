using System.Text;
using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>Parses `git worktree list --porcelain -z`: NUL-terminated attributes, an empty one ending each worktree.</summary>
public static class RepoWorktreeListParser
{
    private const string WorktreeKey = "worktree";
    private const string HeadKey = "HEAD";
    private const string BranchKey = "branch";
    private const string DetachedKey = "detached";
    private const string BareKey = "bare";
    private const string LockedKey = "locked";
    private const string PrunableKey = "prunable";

    public static IReadOnlyList<RepoWorktreeInfo> Parse(ReadOnlySpan<byte> output)
    {
        var worktrees = new List<RepoWorktreeInfo>();
        RepoWorktreeInfo? current = null;
        ReadOnlySpan<byte> rest = output;

        while (!rest.IsEmpty)
        {
            int end = rest.IndexOf(GitRecord.NulSeparator);
            ReadOnlySpan<byte> attribute = end < 0 ? rest : rest[..end];
            rest = end < 0 ? default : rest[(end + 1)..];

            if (attribute.IsEmpty)
            {
                Flush(worktrees, ref current);
                continue;
            }

            current = Apply(Encoding.UTF8.GetString(attribute), current, worktrees.Count == 0);
        }

        Flush(worktrees, ref current);
        return worktrees;
    }

    private static void Flush(List<RepoWorktreeInfo> worktrees, ref RepoWorktreeInfo? current)
    {
        if (current is not null)
        {
            worktrees.Add(current);
            current = null;
        }
    }

    private static RepoWorktreeInfo? Apply(string attribute, RepoWorktreeInfo? current, bool isFirst)
    {
        (string key, string? value) = SplitAttribute(attribute);

        if (key == WorktreeKey)
        {
            return new RepoWorktreeInfo(System.IO.Path.GetFullPath(value ?? string.Empty), GitObjectId.Empty, null, false, false, false, null, false, null, isFirst, false);
        }

        if (current is null)
        {
            return null;
        }

        return key switch
        {
            HeadKey => current with { HeadId = GitObjectId.TryParse(value, out GitObjectId id) ? id : GitObjectId.Empty },
            BranchKey => current with { BranchRef = value },
            DetachedKey => current with { IsDetached = true },
            BareKey => current with { IsBare = true },
            LockedKey => current with { IsLocked = true, LockReason = value },
            PrunableKey => current with { IsPrunable = true, PrunableReason = value },
            _ => current,
        };
    }

    private static (string Key, string? Value) SplitAttribute(string attribute)
    {
        int space = attribute.IndexOf(' ');
        return space < 0 ? (attribute, null) : (attribute[..space], attribute[(space + 1)..]);
    }
}
