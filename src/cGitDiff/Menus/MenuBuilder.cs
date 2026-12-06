using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Wpf.Ui.Controls;
using MenuItem = Wpf.Ui.Controls.MenuItem;

namespace cGitDiff.Menus;

/// <summary>Builds every menu of the app from MenuItemModel lists, so icons, danger styling and disabled tooltips look the same everywhere.</summary>
public static class MenuBuilder
{
    private const string DangerBrushKey = "DangerBrush";
    private const string HeadingStyleKey = "MenuHeaderStyle";
    private const string SecondaryForegroundKey = "T3Brush";
    private const string SecondarySeparator = " · ";
    private const string AccessKeyMarker = "_";
    private const string EscapedAccessKeyMarker = "__";

    public static ContextMenu BuildContextMenu(IEnumerable<MenuItemModel> items)
    {
        var menu = new ContextMenu();
        Populate(menu.Items, items);
        return menu;
    }

    /// <summary>Replaces the entries of a menu or submenu, for menus that rebuild each time they open.</summary>
    public static void Populate(ItemCollection target, IEnumerable<MenuItemModel> items)
    {
        target.Clear();
        var previousWasSeparator = true;
        foreach (var model in items)
        {
            if (model.IsSeparator && previousWasSeparator)
            {
                continue;
            }

            target.Add(BuildEntry(model));
            previousWasSeparator = model.IsSeparator;
        }

        if (target.Count > 0 && target[target.Count - 1] is Separator)
        {
            target.RemoveAt(target.Count - 1);
        }
    }

    private static Control BuildEntry(MenuItemModel model)
    {
        if (model.IsSeparator)
        {
            return new Separator();
        }

        if (model.IsHeading)
        {
            return BuildHeading(model.Header);
        }

        var item = new MenuItem
        {
            Header = HeaderOf(model),
            InputGestureText = model.ShortcutText,
            Command = model.Command,
            CommandParameter = model.CommandParameter,
            IsChecked = model.IsChecked,
        };

        if (model.Icon is { } symbol)
        {
            item.Icon = new SymbolIcon(symbol);
        }

        if (model.Children.Count > 0)
        {
            Populate(item.Items, model.Children);
        }

        ApplyState(item, model);
        return item;
    }

    private static object HeaderOf(MenuItemModel model)
    {
        if (model.SecondaryText is null)
        {
            return model.Header.Replace(AccessKeyMarker, EscapedAccessKeyMarker, StringComparison.Ordinal);
        }

        // A text block shows the underscore as it is, and its second run is dimmed with the tertiary text brush.
        var text = new System.Windows.Controls.TextBlock();
        text.Inlines.Add(new Run(model.Header));
        var secondary = new Run(SecondarySeparator + model.SecondaryText);
        secondary.SetResourceReference(TextElement.ForegroundProperty, SecondaryForegroundKey);
        text.Inlines.Add(secondary);
        return text;
    }

    private static MenuItem BuildHeading(string text)
    {
        // A menu item that never takes the mouse or the keyboard, so the title reads as a label between the entries.
        var heading = new MenuItem { Header = text };
        heading.SetResourceReference(FrameworkElement.StyleProperty, HeadingStyleKey);
        return heading;
    }

    private static void ApplyState(MenuItem item, MenuItemModel model)
    {
        if (model.IsDanger)
        {
            item.SetResourceReference(Control.ForegroundProperty, DangerBrushKey);
        }

        if (model.IsEnabled)
        {
            return;
        }

        item.IsEnabled = false;
        if (model.DisabledReason is not null)
        {
            item.ToolTip = model.DisabledReason;
            ToolTipService.SetShowOnDisabled(item, true);
        }
    }
}
