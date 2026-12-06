namespace cGitDiff.Menus;

/// <summary>Merges the entries several features contribute to one menu: grouped, ordered, one separator between groups.</summary>
public static class MenuMerger
{
    public static IReadOnlyList<MenuItemModel> Merge(IEnumerable<MenuItemModel> contributions)
    {
        var groups = contributions
            .Where(item => !item.IsSeparator)
            .GroupBy(item => item.Group, StringComparer.Ordinal)
            .Select(group => group.OrderBy(item => item.Order).ToList())
            .OrderBy(group => group[0].Order)
            .ThenBy(group => group[0].Group, StringComparer.Ordinal)
            .ToList();

        var merged = new List<MenuItemModel>();
        foreach (var group in groups)
        {
            if (merged.Count > 0)
            {
                merged.Add(MenuItemModel.Separator());
            }

            merged.AddRange(group);
        }

        return merged;
    }
}
