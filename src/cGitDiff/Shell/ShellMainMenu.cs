using System.IO;
using System.Windows.Input;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Themes;
using Wpf.Ui.Controls;

namespace cGitDiff.Shell;

/// <summary>Everything the main menu needs, so the menu can be built and tested without a window.</summary>
public sealed record ShellMainMenuInput(
    RepoContext? Repo,
    IReadOnlyList<ShellRecentRepository> Recent,
    ThemePreference Theme,
    bool IsNormal,
    string? DisabledReason,
    ICommand OpenCommand,
    ICommand OpenRecentCommand,
    ICommand CloneCommand,
    ICommand CreateCommand,
    ICommand CloseCommand,
    ICommand SetThemeCommand,
    ICommand SettingsCommand,
    ICommand AboutCommand,
    IReadOnlyList<MenuItemModel> Contributions);

/// <summary>Builds the entries of the main menu: the repository section with what features contribute, then theme, settings and about.</summary>
public static class ShellMainMenu
{
    private const string RepositoryGroup = "Repository";
    private const string ThemeGroup = "Theme";
    private const string SettingsGroup = "Settings";
    private const string AboutGroup = "About";
    private const int HeadingOrder = -1;
    private const int RepositoryOrder = 0;
    private const int ContributionOrder = 100;
    private const int CloseOrder = 1000;
    private const int ThemeOrder = 2000;
    private const int SettingsOrder = 3000;
    private const int AboutOrder = 4000;

    public static IReadOnlyList<MenuItemModel> Build(ShellMainMenuInput input)
    {
        var items = new List<MenuItemModel>();
        items.AddRange(RepositoryItems(input));
        items.AddRange(input.Contributions.Select(item => Gated(input, item with { Group = RepositoryGroup, Order = ContributionOrder + item.Order })));
        items.AddRange(AppItems(input));
        return MenuMerger.Merge(items);
    }

    private static IEnumerable<MenuItemModel> RepositoryItems(ShellMainMenuInput input)
    {
        yield return MenuItemModel.Heading("Repository") with { Group = RepositoryGroup, Order = HeadingOrder };
        foreach (var recent in input.Recent)
        {
            yield return Gated(input, new MenuItemModel
            {
                Header = FolderName(recent.Path),
                SecondaryText = recent.Path,
                Icon = SymbolRegular.Folder24,
                Command = input.OpenRecentCommand,
                CommandParameter = recent.Path,
                IsChecked = input.Repo is not null && string.Equals(recent.Path, input.Repo.WorktreeRoot, StringComparison.OrdinalIgnoreCase),
                Group = RepositoryGroup,
                Order = RepositoryOrder,
            });
        }

        yield return Gated(input, new MenuItemModel
        {
            Header = "Open repository…",
            Icon = SymbolRegular.FolderOpen24,
            ShortcutText = PaletteShortcuts.Text(PaletteShortcut.OpenRepository),
            Command = input.OpenCommand,
            Group = RepositoryGroup,
            Order = RepositoryOrder + 1,
        });
        yield return Gated(input, new MenuItemModel
        {
            Header = "Clone…",
            Icon = SymbolRegular.CloudArrowDown24,
            Command = input.CloneCommand,
            Group = RepositoryGroup,
            Order = RepositoryOrder + 2,
        });
        yield return Gated(input, new MenuItemModel
        {
            Header = "Create repository…",
            Icon = SymbolRegular.Add24,
            Command = input.CreateCommand,
            Group = RepositoryGroup,
            Order = RepositoryOrder + 3,
        });
        yield return Gated(input, new MenuItemModel
        {
            Header = "Close repository",
            Icon = SymbolRegular.Dismiss24,
            Command = input.CloseCommand,
            IsEnabled = input.IsNormal && input.Repo is not null,
            DisabledReason = input.DisabledReason,
            Group = RepositoryGroup,
            Order = CloseOrder,
        });
    }

    private static IEnumerable<MenuItemModel> AppItems(ShellMainMenuInput input)
    {
        yield return MenuItemModel.Heading("Theme") with { Group = ThemeGroup, Order = ThemeOrder };
        yield return ThemeItem(input, "Use system setting", SymbolRegular.Desktop24, ThemePreference.System, ThemeOrder + 1);
        yield return ThemeItem(input, "Light", SymbolRegular.WeatherSunny24, ThemePreference.Light, ThemeOrder + 2);
        yield return ThemeItem(input, "Dark", SymbolRegular.WeatherMoon24, ThemePreference.Dark, ThemeOrder + 3);
        yield return new MenuItemModel
        {
            Header = "Settings",
            Icon = SymbolRegular.Settings24,
            ShortcutText = PaletteShortcuts.Text(PaletteShortcut.Settings),
            Command = input.SettingsCommand,
            Group = SettingsGroup,
            Order = SettingsOrder,
        };
        yield return new MenuItemModel
        {
            Header = "About cGitDiff",
            Icon = SymbolRegular.Info24,
            Command = input.AboutCommand,
            Group = AboutGroup,
            Order = AboutOrder,
        };
    }

    private static string FolderName(string path)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return name.Length > 0 ? name : path;
    }

    private static MenuItemModel ThemeItem(ShellMainMenuInput input, string header, SymbolRegular icon, ThemePreference preference, int order)
    {
        return new MenuItemModel
        {
            Header = header,
            Icon = icon,
            Command = input.SetThemeCommand,
            CommandParameter = preference,
            IsChecked = input.Theme == preference,
            RadioGroup = ThemeGroup,
            Group = ThemeGroup,
            Order = order,
        };
    }

    private static MenuItemModel Gated(ShellMainMenuInput input, MenuItemModel item)
    {
        return input.IsNormal ? item : item with { IsEnabled = false, DisabledReason = input.DisabledReason };
    }
}
