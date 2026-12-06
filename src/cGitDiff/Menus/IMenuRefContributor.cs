using cGitDiff.Menus;

namespace cGitDiff.Menus;

/// <summary>Adds entries to the menus of branch and tag rows in the pickers and the ref pills in History; register it scoped.</summary>
public interface IMenuRefContributor
{
    IReadOnlyList<MenuItemModel> GetItems(MenuRefContext context);
}
