using System.IO;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;

namespace cGitDiff.Shell;

/// <summary>Builds the window title: the repository, the worktree when it is not the main one, and the app name.</summary>
public static class ShellTitle
{
    private const string GitDirectoryName = ".git";
    private const string BisectSuffix = "Bisect Mode";

    public static string Format(RepoContext? repo, AppMode mode)
    {
        if (repo is null)
        {
            return AppIdentity.Name;
        }

        var name = RepoName(repo);
        if (mode == AppMode.Bisect)
        {
            return $"{name} — {BisectSuffix}";
        }

        var worktree = repo.IsMainWorktree ? name : $"{name} · {repo.DisplayName}";
        return $"{worktree} — {AppIdentity.Name}";
    }

    /// <summary>The folder of the main worktree, which names the repository whichever worktree is focused.</summary>
    public static string RepoName(RepoContext repo)
    {
        if (repo.IsMainWorktree)
        {
            return repo.DisplayName;
        }

        var commonDir = Path.TrimEndingDirectorySeparator(repo.CommonDir);
        var folder = Path.GetFileName(commonDir) == GitDirectoryName ? Path.GetDirectoryName(commonDir) : commonDir;
        return string.IsNullOrEmpty(folder) ? repo.DisplayName : Path.GetFileName(folder);
    }
}
