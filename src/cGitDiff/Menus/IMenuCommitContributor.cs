using cGitDiff.Menus;

namespace cGitDiff.Menus;

/// <summary>Adds entries to the commit menu of History and Global; register it scoped.</summary>
public interface IMenuCommitContributor
{
    IReadOnlyList<MenuItemModel> GetItems(MenuCommitContext context);
}
