using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Menus;

/// <summary>Where the files of a menu come from.</summary>
public enum MenuFileSourceKind
{
    WorkingTree,
    Index,
    Commit,
}

/// <summary>The source of the files a menu was opened on; CommitId is empty unless the kind is Commit.</summary>
public readonly record struct MenuFileSource(MenuFileSourceKind Kind, GitObjectId CommitId)
{
    public static MenuFileSource WorkingTree => new(MenuFileSourceKind.WorkingTree, default);

    public static MenuFileSource Index => new(MenuFileSourceKind.Index, default);

    public static MenuFileSource Commit(GitObjectId commitId)
    {
        return new MenuFileSource(MenuFileSourceKind.Commit, commitId);
    }
}

/// <summary>Which menu asked for the items: a file's context menu, or the ⋯ menu of the diff header.</summary>
public enum MenuFileSurface
{
    ContextMenu,
    DiffMore,
}

/// <summary>What a file menu was opened on: the repository-relative paths and where they come from.</summary>
public sealed record MenuFileContext(RepoContext Repo, IReadOnlyList<string> Paths, MenuFileSource Source)
{
    public MenuFileSurface Surface { get; init; } = MenuFileSurface.ContextMenu;
}
