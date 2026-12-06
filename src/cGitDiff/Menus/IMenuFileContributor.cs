using cGitDiff.Menus;

namespace cGitDiff.Menus;

/// <summary>Adds entries to the file menus of Changes, History details and the diff header; register it scoped.</summary>
public interface IMenuFileContributor
{
    IReadOnlyList<MenuItemModel> GetItems(MenuFileContext context);
}
