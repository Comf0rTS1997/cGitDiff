using cGitDiff.AppModes;

namespace cGitDiff.Menus;

/// <summary>Shows the items of a window in a blocking mode as disabled with the reason, never hidden.</summary>
public static class MenuGateExtensions
{
    public static IReadOnlyList<MenuItemModel> DisabledWhileGated(this IEnumerable<MenuItemModel> items, IAppModeGate gate)
    {
        return gate.IsNormal ? [.. items] : Disabled(items, gate.DisabledReason);
    }

    private static IReadOnlyList<MenuItemModel> Disabled(IEnumerable<MenuItemModel> items, string? reason)
    {
        return [.. items.Select(item => item.IsSeparator ? item : item with { IsEnabled = false, DisabledReason = reason, Children = Disabled(item.Children, reason) })];
    }
}
