using System.Text.RegularExpressions;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Undo;

/// <summary>Finds a branch deletion that is the newest write this session ran in a worktree, since git keeps no reflog for a deleted branch.</summary>
internal sealed partial class UndoBranchDeletion
{
    private const string BranchCommand = "branch";
    private const string SafeDeleteSwitch = "-d";
    private const string ForceDeleteSwitch = "-D";
    private const int DeleteArgCount = 3;

    private readonly GitCommandLog log;

    public UndoBranchDeletion(GitCommandLog log)
    {
        this.log = log;
    }

    /// <summary>The deleted branch name and the abbreviated tip git printed, or null when the newest write was something else.</summary>
    public (string Name, string AbbreviatedTip)? FindNewest(RepoContext repo)
    {
        IReadOnlyList<GitCommandLogEntry> entries = log.Entries;

        for (int i = entries.Count - 1; i >= 0; i--)
        {
            GitCommandLogEntry entry = entries[i];

            if (entry.Access != GitAccess.Write || entry.State != GitRunState.Succeeded || !IsSameWorktree(entry, repo))
            {
                continue;
            }

            return ParseDeletion(entry);
        }

        return null;
    }

    private static bool IsSameWorktree(GitCommandLogEntry entry, RepoContext repo)
    {
        return string.Equals(entry.WorkingDirectory, repo.WorktreeRoot, StringComparison.OrdinalIgnoreCase);
    }

    private static (string Name, string AbbreviatedTip)? ParseDeletion(GitCommandLogEntry entry)
    {
        IReadOnlyList<string> args = entry.Args;
        bool isDelete = args.Count == DeleteArgCount && args[0] == BranchCommand && args[1] is SafeDeleteSwitch or ForceDeleteSwitch;

        if (!isDelete)
        {
            return null;
        }

        Match match = Deleted().Match(entry.StdoutPreview);
        return match.Success && match.Groups["name"].Value == args[2] ? (args[2], match.Groups["tip"].Value) : null;
    }

    [GeneratedRegex(@"Deleted branch (?<name>\S+) \(was (?<tip>[0-9a-f]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex Deleted();
}
