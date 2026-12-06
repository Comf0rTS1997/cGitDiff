using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Menus;

namespace cGitDiff.Picker;

/// <summary>The popup that opens above a status bar button: wires focus, light dismiss, keys and row menus for a PickerViewModel.</summary>
public partial class PickerFlyout : UserControl
{
    public static readonly DependencyProperty PlacementTargetProperty = DependencyProperty.Register(
        nameof(PlacementTarget),
        typeof(UIElement),
        typeof(PickerFlyout),
        new PropertyMetadata(null, OnPlacementTargetChanged));

    public static readonly DependencyProperty AlignmentProperty = DependencyProperty.Register(
        nameof(Alignment),
        typeof(PickerFlyoutAlignment),
        typeof(PickerFlyout),
        new PropertyMetadata(PickerFlyoutAlignment.Left));

    private const double PlacementGap = 4;

    private Window? hostWindow;
    private bool isMenuOpen;

    public PickerFlyout()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        FlyoutPopup.Opened += OnPopupOpened;
        FlyoutPopup.Closed += OnPopupClosed;
        FlyoutRoot.PreviewKeyDown += OnRootPreviewKeyDown;
        FilterBox.ContextMenuOpening += OnFilterContextMenuOpening;
        RowList.PreviewMouseRightButtonUp += OnRowRightClicked;
        RowList.PreviewMouseLeftButtonUp += OnRowClicked;
        RowList.SelectionChanged += OnSelectionChanged;
        RowList.AddHandler(ToolTipService.ToolTipOpeningEvent, new ToolTipEventHandler(OnToolTipOpening));
    }

    /// <summary>The status bar button the flyout opens above; clicks on it are left to the button.</summary>
    public UIElement? PlacementTarget
    {
        get => (UIElement?)GetValue(PlacementTargetProperty);
        set => SetValue(PlacementTargetProperty, value);
    }

    public PickerFlyoutAlignment Alignment
    {
        get => (PickerFlyoutAlignment)GetValue(AlignmentProperty);
        set => SetValue(AlignmentProperty, value);
    }

    private PickerViewModel? ViewModel => DataContext as PickerViewModel;

    private static void OnPlacementTargetChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((PickerFlyout)sender).FlyoutPopup.PlacementTarget = e.NewValue as UIElement;
    }

    private static bool IsWithin(DependencyObject? source, DependencyObject? container)
    {
        for (var node = source; node is not null; node = ParentOf(node))
        {
            if (ReferenceEquals(node, container))
            {
                return true;
            }
        }

        return false;
    }

    private static DependencyObject? ParentOf(DependencyObject node)
    {
        var visual = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : null;
        return visual ?? LogicalTreeHelper.GetParent(node);
    }

    private static PickerItem? ItemOf(DependencyObject? source)
    {
        for (var node = source; node is not null; node = ParentOf(node))
        {
            if (node is FrameworkElement { DataContext: PickerItem item })
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>Sets the Top placement's offsets in device-independent units so the card, not its shadow margin, sits a gap above the button.</summary>
    internal void AlignWithTarget()
    {
        var bleed = FlyoutRoot.Margin;
        var targetWidth = (PlacementTarget as FrameworkElement)?.ActualWidth ?? 0;
        FlyoutPopup.VerticalOffset = bleed.Bottom - PlacementGap;
        FlyoutPopup.HorizontalOffset = Alignment == PickerFlyoutAlignment.Right ? targetWidth - FlyoutRoot.Width - bleed.Left : -bleed.Left;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AlignWithTarget();
    }

    private void OnPopupOpened(object? sender, EventArgs e)
    {
        // The button may have changed width since the last open, which moves a right-aligned flyout.
        AlignWithTarget();
        hostWindow = Window.GetWindow(this);
        if (hostWindow is not null)
        {
            hostWindow.PreviewMouseDown += OnHostMouseDown;
            hostWindow.Deactivated += OnHostMoved;
            hostWindow.LocationChanged += OnHostMoved;
            hostWindow.SizeChanged += OnHostSizeChanged;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Keyboard.Focus(FilterBox));
    }

    private void OnPopupClosed(object? sender, EventArgs e)
    {
        if (hostWindow is null)
        {
            return;
        }

        hostWindow.PreviewMouseDown -= OnHostMouseDown;
        hostWindow.Deactivated -= OnHostMoved;
        hostWindow.LocationChanged -= OnHostMoved;
        hostWindow.SizeChanged -= OnHostSizeChanged;
        hostWindow = null;
    }

    private void OnHostMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (isMenuOpen || e.OriginalSource is not DependencyObject source)
        {
            return;
        }

        if (!IsWithin(source, FlyoutRoot) && !IsWithin(source, PlacementTarget))
        {
            ViewModel?.Close();
        }
    }

    private void OnHostMoved(object? sender, EventArgs e)
    {
        ViewModel?.Close();
    }

    private void OnHostSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ViewModel?.Close();
    }

    private void OnRootPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (isMenuOpen)
        {
            return;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            ViewModel?.Close();
            e.Handled = true;
            return;
        }

        var isMenuKey = key == Key.Apps || (key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift);
        if (isMenuKey && RowList.SelectedItem is PickerItem selected)
        {
            ShowMenu(selected, MenuPlacementFor(selected));
            e.Handled = true;
        }
    }

    private void OnFilterContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if (!isMenuOpen && RowList.SelectedItem is PickerItem selected)
        {
            ShowMenu(selected, MenuPlacementFor(selected));
        }
    }

    private void OnRowRightClicked(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not FrameworkElement source || ItemOf(source) is not { } item || ViewModel is not { } viewModel)
        {
            return;
        }

        e.Handled = true;
        viewModel.SelectedItem = item;
        ShowMenu(item, source);
    }

    private void OnRowClicked(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemOf(source) is { } item)
        {
            ViewModel?.ActivateCommand.Execute(item);
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RowList.SelectedItem is { } selected)
        {
            RowList.ScrollIntoView(selected);
        }
    }

    private void OnToolTipOpening(object sender, ToolTipEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemOf(source) is { } item)
        {
            ViewModel?.RequestToolTip(item);
        }
    }

    private FrameworkElement MenuPlacementFor(PickerItem item)
    {
        return RowList.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement ?? FilterBox;
    }

    private void ShowMenu(PickerItem item, FrameworkElement placement)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        var menu = MenuBuilder.BuildContextMenu(viewModel.BuildMenuFor(item));
        menu.PlacementTarget = placement;
        menu.Opened += (_, _) => isMenuOpen = true;
        menu.Closed += (_, _) => isMenuOpen = false;
        menu.IsOpen = true;
    }
}
