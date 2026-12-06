using cGitDiff.Core.Repo;
using cGitDiff.Menus;

namespace cGitDiff.Menus;

/// <summary>What the shell menu was opened on; Repo is null on the welcome page.</summary>
public sealed record MenuShellContext(RepoContext? Repo);

/// <summary>Adds entries to the Repository section of the shell menu, such as Repository settings and submodules; register it scoped.</summary>
public interface IMenuShellContributor
{
    IReadOnlyList<MenuItemModel> GetItems(MenuShellContext context);
}
