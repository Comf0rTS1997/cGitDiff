using System.Windows.Input;
using Wpf.Ui.Controls;

namespace cGitDiff.Menus;

/// <summary>An immutable description of one menu entry; MenuBuilder turns a list of them into a WPF menu.</summary>
public sealed record MenuItemModel
{
    public string Header { get; init; } = string.Empty;

    public SymbolRegular? Icon { get; init; }

    public string? ShortcutText { get; init; }

    /// <summary>A dim second part after the header, such as the path after a repository name.</summary>
    public string? SecondaryText { get; init; }

    public ICommand? Command { get; init; }

    public object? CommandParameter { get; init; }

    public bool IsEnabled { get; init; } = true;

    /// <summary>Shown as the tooltip while the entry is disabled.</summary>
    public string? DisabledReason { get; init; }

    public bool IsDanger { get; init; }

    public bool IsChecked { get; init; }

    /// <summary>Entries of one radio group show a check on the picked one; the command does the picking.</summary>
    public string? RadioGroup { get; init; }

    public bool IsSeparator { get; init; }

    /// <summary>A section title such as "Repository": drawn small and dim, never picked.</summary>
    public bool IsHeading { get; init; }

    public IReadOnlyList<MenuItemModel> Children { get; init; } = [];

    /// <summary>Contributions with the same group stay together; a separator is drawn between groups.</summary>
    public string Group { get; init; } = string.Empty;

    /// <summary>Sorts entries inside a group, and groups by their lowest order.</summary>
    public int Order { get; init; }

    public static MenuItemModel Separator()
    {
        return new MenuItemModel { IsSeparator = true };
    }

    public static MenuItemModel Heading(string text)
    {
        return new MenuItemModel { Header = text, IsHeading = true };
    }

    public static MenuItemModel Action(string header, ICommand command)
    {
        return new MenuItemModel { Header = header, Command = command };
    }

    public static MenuItemModel Submenu(string header, IReadOnlyList<MenuItemModel> children)
    {
        return new MenuItemModel { Header = header, Children = children };
    }
}
