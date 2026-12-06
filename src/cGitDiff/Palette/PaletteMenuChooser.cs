using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Dialogs;
using cGitDiff.Menus;

namespace cGitDiff.Palette;

/// <summary>Lets a palette command pick a target and then one of the actions the UI offers for it, so the palette reaches the same operations as the menus.</summary>
public sealed class PaletteMenuChooser
{
    public const int MaxChoices = 30;

    private const string FilterLabel = "Name contains";
    private const string PickConfirm = "Choose";
    private const string NothingToDo = "Nothing to choose from.";
    private const string ActionTitle = "Choose an action";
    private const string SubmenuSeparator = " › ";

    private readonly IDialogService dialogs;

    public PaletteMenuChooser(IDialogService dialogs)
    {
        this.dialogs = dialogs;
    }

    /// <summary>The index of the label the user picked, or null when cancelled or empty.</summary>
    public async Task<int?> PickAsync(string title, IReadOnlyList<string> labels)
    {
        if (labels.Count == 0)
        {
            await dialogs.ShowErrorAsync(new ErrorDialogRequest(title, NothingToDo, null));
            return null;
        }

        IReadOnlyList<int> shown = await NarrowAsync(title, labels);

        if (shown.Count == 0)
        {
            return null;
        }

        var choices = shown.Select(index => new DialogChoice(labels[index], null)).ToList();
        int? picked = await dialogs.ChooseAsync(new ChoiceDialogRequest(title, null, choices, 0, PickConfirm));
        return picked is { } chosen ? shown[chosen] : null;
    }

    /// <summary>Lists the enabled items of a menu, submenus flattened with a separator in their label, and runs the one the user picks.</summary>
    public async Task RunAsync(string title, IReadOnlyList<MenuItemModel> menu)
    {
        List<(string Label, MenuItemModel Item)> actions = Flatten(menu, string.Empty).ToList();
        int? picked = await PickAsync(title + " — " + ActionTitle, [.. actions.Select(action => action.Label)]);

        if (picked is not { } index)
        {
            return;
        }

        MenuItemModel item = actions[index].Item;

        if (item.Command is { } command && command.CanExecute(item.CommandParameter))
        {
            await Execute(command, item.CommandParameter);
        }
    }

    private static IEnumerable<(string Label, MenuItemModel Item)> Flatten(IEnumerable<MenuItemModel> items, string prefix)
    {
        foreach (MenuItemModel item in items.Where(candidate => !candidate.IsSeparator && candidate.IsEnabled))
        {
            string label = prefix + item.Header;

            if (item.Children.Count > 0)
            {
                foreach ((string Label, MenuItemModel Item) child in Flatten(item.Children, label + SubmenuSeparator))
                {
                    yield return child;
                }

                continue;
            }

            if (item.Command is not null)
            {
                yield return (label, item);
            }
        }
    }

    private static Task Execute(ICommand command, object? parameter)
    {
        if (command is IAsyncRelayCommand asyncCommand)
        {
            return asyncCommand.ExecuteAsync(parameter);
        }

        command.Execute(parameter);
        return Task.CompletedTask;
    }

    private async Task<IReadOnlyList<int>> NarrowAsync(string title, IReadOnlyList<string> labels)
    {
        if (labels.Count <= MaxChoices)
        {
            return [.. Enumerable.Range(0, labels.Count)];
        }

        string? filter = await dialogs.PromptTextAsync(new PromptDialogRequest(title, FilterLabel, string.Empty, PickConfirm, _ => null));

        if (filter is null)
        {
            return [];
        }

        return [.. Enumerable.Range(0, labels.Count).Where(index => labels[index].Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase)).Take(MaxChoices)];
    }
}
