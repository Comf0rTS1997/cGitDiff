using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using cGitDiff.Menus;

namespace cGitDiff.Diff;

/// <summary>The shared diff control; the host sets its DataContext to a DiffViewModel, or shows it through the data template in DiffResources.xaml.</summary>
public partial class DiffView : UserControl
{
    public DiffView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        GotKeyboardFocus += OnGotKeyboardFocus;
    }

    private DiffViewModel? ViewModel => DataContext as DiffViewModel;

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);

        if (ViewModel is not { } viewModel)
        {
            return;
        }

        if (e.Key == Key.F7 ? HandleNavigation(viewModel) : HandleSelectionKey(viewModel, e.Key))
        {
            e.Handled = true;
        }
    }

    // F7 and Shift+F7 step through the changes of the focused diff; the palette commands do the same for the diff touched last.
    private static bool HandleNavigation(DiffViewModel viewModel)
    {
        ModifierKeys modifiers = Keyboard.Modifiers;

        if (modifiers == ModifierKeys.None)
        {
            viewModel.NextChangeCommand.Execute(null);
            return true;
        }

        if (modifiers == ModifierKeys.Shift)
        {
            viewModel.PreviousChangeCommand.Execute(null);
            return true;
        }

        return false;
    }

    private static bool HandleSelectionKey(DiffViewModel viewModel, Key key)
    {
        if (!viewModel.HasSelection || Keyboard.Modifiers != ModifierKeys.None)
        {
            return false;
        }

        switch (key)
        {
            case Key.Escape:
                viewModel.ClearSelectionCommand.Execute(null);
                return true;
            case Key.S when viewModel.CanStageSelection:
                viewModel.StageSelectedLinesCommand.Execute(null);
                return true;
            case Key.U when viewModel.CanUnstageSelection:
                viewModel.UnstageSelectedLinesCommand.Execute(null);
                return true;
            default:
                return false;
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is DiffViewModel old)
        {
            old.OnViewUnloaded();
        }

        TextHost.Bind(e.NewValue as DiffViewModel);

        if (e.NewValue is DiffViewModel current && IsLoaded)
        {
            current.OnViewLoaded();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        TextHost.Bind(ViewModel);
        ViewModel?.OnViewLoaded();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        TextHost.Unbind();
        ViewModel?.OnViewUnloaded();
    }

    private void OnGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        ViewModel?.OnViewFocused();
    }

    private void OnWhitespaceClick(object sender, RoutedEventArgs e)
    {
        OpenMenu((FrameworkElement)sender, ViewModel?.BuildWhitespaceMenu());
    }

    private void OnContextClick(object sender, RoutedEventArgs e)
    {
        OpenMenu((FrameworkElement)sender, ViewModel?.BuildContextMenu());
    }

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        OpenMenu((FrameworkElement)sender, ViewModel?.BuildMoreMenu(HeaderPanel.FoldedIds));
    }

    private static void OpenMenu(FrameworkElement anchor, IReadOnlyList<MenuItemModel>? items)
    {
        if (items is null)
        {
            return;
        }

        ContextMenu menu = MenuBuilder.BuildContextMenu(items);
        menu.PlacementTarget = anchor;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
