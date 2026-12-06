using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using cGitDiff.Menus;
using cGitDiff.Stash;

namespace cGitDiff.Changes;

/// <summary>The file list view: turns mouse and key input into view model calls and opens the menus; the rows themselves are templates.</summary>
public partial class ChangesFileList : UserControl, IStashTossRowSource
{
    private const string GroupMenuTag = "GroupMenu";
    private const int DoubleClick = 2;
    private const double MostlyVisible = 0.5;

    private readonly IStashTossFrames slideFrames = new StashTossRenderingFrames();
    private ChangesViewModel? viewModel;

    public ChangesFileList()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Unloaded += OnUnloaded;
        FileList.PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
        FileList.PreviewMouseRightButtonDown += OnPreviewMouseRightButtonDown;
        FileList.PreviewKeyDown += OnPreviewKeyDown;
        FileList.ContextMenuOpening += OnContextMenuOpening;
        FileList.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnButtonClick));
    }

    public IReadOnlyList<StashTossSourceRow> VisibleRows(StashTossRequest request, int maximum)
    {
        if (StashTossTreeSearch.Find<ScrollContentPresenter>(FileList) is not { ActualHeight: > 0 } viewport || StashTossTreeSearch.Find<VirtualizingPanel>(viewport) is not { } host)
        {
            return [];
        }

        var rows = new List<(double Top, StashTossSourceRow Row)>();

        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(host); index++)
        {
            if (VisualTreeHelper.GetChild(host, index) is not ListBoxItem { DataContext: ChangesFileItem file } row || !request.Takes(GroupOf(file), file.Path, file.Entry.IsUntracked))
            {
                continue;
            }

            double top = row.TransformToAncestor(viewport).Transform(new Point(0, 0)).Y;
            double shownTop = Math.Max(top, 0);
            double shownBottom = Math.Min(top + row.ActualHeight, viewport.ActualHeight);

            if (shownBottom - shownTop >= row.ActualHeight * MostlyVisible)
            {
                rows.Add((top, new StashTossSourceRow(row, new Rect(0, shownTop - top, row.ActualWidth, shownBottom - shownTop))));
            }
        }

        return [.. rows.OrderBy(entry => entry.Top).Take(maximum).Select(entry => entry.Row)];
    }

    private static StashTossFileGroup GroupOf(ChangesFileItem file)
    {
        return file.Group switch
        {
            ChangesGroupKind.Conflicts => StashTossFileGroup.Conflicts,
            ChangesGroupKind.Staged => StashTossFileGroup.Staged,
            _ => StashTossFileGroup.Unstaged,
        };
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (viewModel is not null)
        {
            viewModel.ScrollRequested -= OnScrollRequested;
        }

        SlideHost.Detach();
        viewModel = e.NewValue as ChangesViewModel;

        if (viewModel is not null)
        {
            viewModel.ScrollRequested += OnScrollRequested;
            SlideHost.Attach(viewModel.Slide, FileList, slideFrames);
        }
    }

    // A page left mid-slide must not keep a row hidden for when it comes back.
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        SlideHost.Cancel();
    }

    private void OnScrollRequested(object? sender, ChangesFileItem item)
    {
        FileList.ScrollIntoView(item);
    }

    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (viewModel is null || IsInsideButton(e.OriginalSource))
        {
            return;
        }

        switch (ItemAt(e.OriginalSource))
        {
            case ChangesFileItem file:
                FileList.Focus();
                viewModel.SelectItem(file, Keyboard.Modifiers.HasFlag(ModifierKeys.Control), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));

                if (e.ClickCount == DoubleClick)
                {
                    viewModel.ActivateItemCommand.Execute(file);
                }

                e.Handled = true;
                break;
            case ChangesFolderItem folder:
                FileList.Focus();
                viewModel.ToggleFolderCommand.Execute(folder);
                e.Handled = true;
                break;
        }
    }

    private void OnPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        FileList.ContextMenu = null;

        if (viewModel is null || ItemAt(e.OriginalSource) is not ChangesFileItem file)
        {
            return;
        }

        FileList.Focus();
        FileList.ContextMenu = MenuBuilder.BuildContextMenu(viewModel.BuildFileMenu(file));
    }

    private void OnContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        bool fromKeyboard = e.CursorLeft < 0;

        if (!fromKeyboard)
        {
            e.Handled = FileList.ContextMenu is null;
            return;
        }

        e.Handled = true;

        if (viewModel?.Selection.Primary is { } primary)
        {
            ContextMenu menu = MenuBuilder.BuildContextMenu(viewModel.BuildFileMenu(primary));
            menu.PlacementTarget = FileList;
            menu.IsOpen = true;
        }
    }

    private void OnButtonClick(object sender, RoutedEventArgs e)
    {
        if (viewModel is null || e.OriginalSource is not Button { Tag: GroupMenuTag } button || button.DataContext is not ChangesGroupHeaderItem header)
        {
            return;
        }

        ContextMenu menu = MenuBuilder.BuildContextMenu(viewModel.BuildGroupMenu(header.Kind));
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (viewModel is not null)
        {
            e.Handled = viewModel.HandleKey(e.Key, Keyboard.Modifiers);
        }
    }

    private static bool IsInsideButton(object source)
    {
        for (DependencyObject? node = source as DependencyObject; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is ButtonBase)
            {
                return true;
            }

            if (node is ListBoxItem)
            {
                return false;
            }
        }

        return false;
    }

    private static ChangesListItem? ItemAt(object source)
    {
        for (DependencyObject? node = source as DependencyObject; node is not null; node = GetParent(node))
        {
            if (node is ListBoxItem { DataContext: ChangesListItem item })
            {
                return item;
            }
        }

        return null;
    }

    private static DependencyObject? GetParent(DependencyObject node)
    {
        return node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
    }
}
