using cGitDiff.Core.Compare;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Workspace;

namespace cGitDiff.Compare;

/// <summary>Names a comparison: the window key that makes asking for the same pair bring its window forward, and the window title.</summary>
public static class CompareKey
{
    public const string WorkingTreeLabel = "uncommitted";

    private const string ThreeDots = "...";
    private const string TwoDots = "..";
    private const string RepoSeparator = "@";
    private const string TitleFormat = "{0} — Compare — {1}";
    private const string WorkingTreeFormat = "{0} ↔ uncommitted files";
    private const int ShortShaLength = 7;

    /// <summary>The pair and the repository, so two repositories with a main and a feature branch do not share a window; the dots a user toggles later are not part of it.</summary>
    public static string For(RepoContext repo, CompareSpec spec)
    {
        string repoKey = WorkspaceKeys.ForWorktree(spec.IsWorkingTree ? repo.WorktreeRoot : repo.CommonDir);
        return $"{spec.From}{ThreeDots}{spec.To ?? WorkingTreeLabel}{RepoSeparator}{repoKey}";
    }

    /// <summary>The window title: A...B, A..B, A ↔ uncommitted files, or A alone while the second side is not picked yet, then the repository.</summary>
    public static string TitleOf(CompareSpec spec, string repoName)
    {
        string pair = spec.To switch
        {
            null => string.Format(WorkingTreeFormat, Shorten(spec.From)),
            { Length: 0 } => Shorten(spec.From),
            { } to => $"{Shorten(spec.From)}{(spec.ThreeDot ? ThreeDots : TwoDots)}{Shorten(to)}",
        };
        return string.Format(TitleFormat, pair, repoName);
    }

    private static string Shorten(string revision)
    {
        return GitObjectId.TryParse(revision, out GitObjectId id) ? id.ToShortString(ShortShaLength) : revision;
    }
}
