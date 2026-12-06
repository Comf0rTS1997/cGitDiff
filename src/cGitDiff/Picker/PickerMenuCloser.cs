using System.Windows.Input;
using cGitDiff.Menus;

namespace cGitDiff.Picker;

/// <summary>Makes every command of a menu close the picker first, so choosing an item never leaves the picker open.</summary>
public static class PickerMenuCloser
{
    public static IReadOnlyList<MenuItemModel> CloseFirst(IReadOnlyList<MenuItemModel> items, Action close)
    {
        return items.Select(item => Wrap(item, close)).ToList();
    }

    private static MenuItemModel Wrap(MenuItemModel item, Action close)
    {
        if (item.IsSeparator)
        {
            return item;
        }

        return item with
        {
            Command = item.Command is null ? null : new CloseFirstCommand(item.Command, close),
            Children = item.Children.Count == 0 ? item.Children : CloseFirst(item.Children, close),
        };
    }

    private sealed class CloseFirstCommand : ICommand
    {
        private readonly ICommand inner;
        private readonly Action close;

        public CloseFirstCommand(ICommand inner, Action close)
        {
            this.inner = inner;
            this.close = close;
        }

        public event EventHandler? CanExecuteChanged
        {
            add => inner.CanExecuteChanged += value;
            remove => inner.CanExecuteChanged -= value;
        }

        public bool CanExecute(object? parameter)
        {
            return inner.CanExecute(parameter);
        }

        public void Execute(object? parameter)
        {
            close();
            inner.Execute(parameter);
        }
    }
}
