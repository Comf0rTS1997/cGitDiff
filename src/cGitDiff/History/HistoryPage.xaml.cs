using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using cGitDiff.Menus;

namespace cGitDiff.History;

/// <summary>The History page view: it wires the list, the menus and the details splitter to the view model and holds no logic of its own.</summary>
public partial class HistoryPage : UserControl
{
    private const string DefaultDetailsHeightKey = "HistoryDetailsDefaultHeight";
    private const int HeaderRowIndex = 0;
    private const int ListRowIndex = 1;

    private HistoryViewModel? model;
    private bool isFollowingModel;

    public HistoryPage()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>How a built context menu is shown; tests replace it so no popup window is created.</summary>
    internal Action<ContextMenu> OpenMenu { get; set; } = menu => menu.IsOpen = true;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (model is not null)
        {
            model.ScrollToRowRequested -= OnScrollToRowRequested;
            model.PropertyChanged -= OnModelPropertyChanged;
        }

        model = e.NewValue as HistoryViewModel;

        if (model is null)
        {
            return;
        }

        model.ScrollToRowRequested += OnScrollToRowRequested;
        model.PropertyChanged += OnModelPropertyChanged;
        ApplyDetailsHeight();
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HistoryViewModel.IsDetailsOpen))
        {
            ApplyDetailsHeight();
        }
    }

    private void OnScrollToRowRequested(object? sender, int row)
    {
        if (row < 0 || row >= RowsList.Items.Count)
        {
            return;
        }

        isFollowingModel = true;

        try
        {
            RowsList.SelectedIndex = row;
        }
        finally
        {
            isFollowingModel = false;
        }

        RowsList.ScrollIntoView(RowsList.Items[row]);
    }

    private void OnRowSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!isFollowingModel && e.AddedItems.Count > 0 && e.AddedItems[0] is HistoryRowViewModel row)
        {
            model?.SelectRow(row);
        }
    }

    private void OnRowsScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (model is null || e.ExtentHeight <= 0)
        {
            return;
        }

        double reached = (e.VerticalOffset + e.ViewportHeight) / e.ExtentHeight;
        model.NotifyViewport((int)(reached * model.Rows.Count));
    }

    private void OnRowsPreviewLeftDown(object sender, MouseButtonEventArgs e)
    {
        if (model is null || RowOf(e.OriginalSource) is not { } row)
        {
            return;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            model.CompareWithRow(row);
            e.Handled = true;
            return;
        }

        if (!row.IsUncommitted && row.CommitIndex == model.SelectedCommit)
        {
            model.SelectRow(row);
        }
    }

    private void OnRowsPreviewRightDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
    }

    private void OnRowsDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (model is not null && RowOf(e.OriginalSource) is { } row)
        {
            _ = model.CheckoutRowAsync(row);
        }
    }

    private void OnRowContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: HistoryRowViewModel row } item || model is null)
        {
            return;
        }

        e.Handled = true;
        ShowMenu(item, model.BuildCommitMenu(row), e);
    }

    private void OnPillContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: HistoryRefPill pill } element || model is null)
        {
            return;
        }

        var items = model.BuildPillMenu(pill);

        if (items.Count == 0)
        {
            return;
        }

        e.Handled = true;
        ShowMenu(element, items, e);
    }

    // Opened directly: a ContextMenu assigned inside the opening event can be too late for the first right-click.
    private void ShowMenu(FrameworkElement target, IReadOnlyList<MenuItemModel> items, ContextMenuEventArgs e)
    {
        if (items.Count == 0)
        {
            return;
        }

        ContextMenu menu = MenuBuilder.BuildContextMenu(items);
        menu.PlacementTarget = target;
        menu.Placement = e.CursorLeft < 0 ? PlacementMode.Bottom : PlacementMode.MousePoint;
        OpenMenu(menu);
    }

    private void OnDetailsSplitterDragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (model is not null)
        {
            model.DetailsHeight = DetailsRow.ActualHeight;
        }
    }

    private void ApplyDetailsHeight()
    {
        if (model is null || !model.IsDetailsOpen)
        {
            DetailsRow.Height = GridLength.Auto;
            return;
        }

        double height = model.DetailsHeight > 0 ? model.DetailsHeight : (double)FindResource(DefaultDetailsHeightKey);
        DetailsRow.Height = new GridLength(height);
        LimitDetailsHeight();
    }

    private void OnRootSizeChanged(object sender, SizeChangedEventArgs e)
    {
        LimitDetailsHeight();
    }

    // The details keep the height chosen for them but never more than the header, the least list and the splitter leave, or the pane would hang below the page.
    private void LimitDetailsHeight()
    {
        RowDefinitionCollection rows = Root.RowDefinitions;
        double room = Root.ActualHeight - rows[HeaderRowIndex].ActualHeight - rows[ListRowIndex].MinHeight - DetailsSplitter.Height;
        DetailsRow.MaxHeight = Math.Max(0, room);
    }

    private static HistoryRowViewModel? RowOf(object source)
    {
        DependencyObject? current = source as DependencyObject;

        while (current is not null && current is not ListBoxItem)
        {
            current = current is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
        }

        return (current as ListBoxItem)?.DataContext as HistoryRowViewModel;
    }
}
