namespace cGitDiff.Core.Repo;

/// <summary>Maps a path inside a git dir to the kind of repository change it signals.</summary>
internal static class RepoChangeClassifier
{
    public const string GitDirName = ".git";

    private const string CurrentDirectory = ".";
    private const string IndexFile = "index";
    private const string LockSuffix = ".lock";
    private const string BisectPrefix = "BISECT_";
    private const string WorktreesDir = "worktrees";
    private const string ReftableDir = "reftable";
    private const int WorktreeDirDepth = 2;

    private static readonly char[] Separators = ['\\', '/'];

    private static readonly HashSet<string> IgnoredTopLevel = new(StringComparer.OrdinalIgnoreCase)
    {
        "objects",
        "logs",
        "hooks",
        "info",
        "lfs",
        "modules",
    };

    private static readonly HashSet<string> RefNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "HEAD",
        "packed-refs",
        "refs",
    };

    private static readonly HashSet<string> ConfigNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "config",
        "config.worktree",
    };

    private static readonly HashSet<string> StateNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "MERGE_HEAD",
        "MERGE_MSG",
        "MERGE_MODE",
        "CHERRY_PICK_HEAD",
        "REVERT_HEAD",
        "REBASE_HEAD",
        "rebase-merge",
        "rebase-apply",
        "sequencer",
    };

    public static RepoChangeFlags ClassifyGitDirPath(string relativePath)
    {
        string[] segments = relativePath.Split(Separators, StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length == 0 || segments[^1].EndsWith(LockSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return RepoChangeFlags.None;
        }

        string top = segments[0];

        if (IgnoredTopLevel.Contains(top))
        {
            return RepoChangeFlags.None;
        }

        return ClassifyTopLevel(top, segments.Length);
    }

    public static RepoChangeFlags ClassifyWorktreePath(string relativePath)
    {
        string[] segments = relativePath.Split(Separators, StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length == 0 || segments is [CurrentDirectory])
        {
            return RepoChangeFlags.None;
        }

        if (!string.Equals(segments[0], GitDirName, StringComparison.OrdinalIgnoreCase))
        {
            return RepoChangeFlags.WorkingTree;
        }

        return segments.Length == 1 ? RepoChangeFlags.None : ClassifyGitDirPath(string.Join('/', segments.Skip(1)));
    }

    private static RepoChangeFlags ClassifyTopLevel(string top, int depth)
    {
        if (string.Equals(top, IndexFile, StringComparison.OrdinalIgnoreCase))
        {
            return RepoChangeFlags.Index;
        }

        if (RefNames.Contains(top))
        {
            return RepoChangeFlags.Refs;
        }

        if (string.Equals(top, WorktreesDir, StringComparison.OrdinalIgnoreCase))
        {
            return depth <= WorktreeDirDepth ? RepoChangeFlags.Refs : RepoChangeFlags.None;
        }

        if (ConfigNames.Contains(top))
        {
            return RepoChangeFlags.Config;
        }

        if (string.Equals(top, ReftableDir, StringComparison.OrdinalIgnoreCase))
        {
            return RepoChangeFlags.Refs | RepoChangeFlags.State;
        }

        bool isState = StateNames.Contains(top) || top.StartsWith(BisectPrefix, StringComparison.OrdinalIgnoreCase);
        return isState ? RepoChangeFlags.State : RepoChangeFlags.None;
    }
}
