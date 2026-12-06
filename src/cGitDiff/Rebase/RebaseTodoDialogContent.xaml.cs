using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace cGitDiff.Rebase;

/// <summary>The view of the rebase editor: it carries the drag and the keys to the view model and holds no logic of its own.</summary>
public partial class RebaseTodoDialogContent : UserControl
{
    private const string DragFormat = "cGitDiff.RebaseRow";
    private const string HandleName = "Handle";

    private Point dragStart;
    private bool dragArmed;
    private ListBoxItem? dropTarget;

    public RebaseTodoDialogContent()
    {
        InitializeComponent();
        PreviewKeyDown += OnPreviewKeyDown;
        RowList.PreviewMouseLeftButtonDown += OnPreviewMouseDown;
        RowList.PreviewMouseMove += OnPreviewMouseMove;
        RowList.Drop += OnDrop;
        RowList.DragOver += OnDragOver;
        RowList.DragLeave += OnDragLeave;
    }

    private RebaseTodoDialogViewModel? Model => DataContext as RebaseTodoDialogViewModel;

    private static ListBoxItem? ItemOf(object? source)
    {
        var current = source as DependencyObject;

        while (current is not null and not ListBoxItem)
        {
            current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
        }

        return current as ListBoxItem;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Model is not { } model || e.OriginalSource is TextBox)
        {
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey is Key.Up or Key.Down)
        {
            (e.SystemKey == Key.Up ? model.MoveUpCommand : model.MoveDownCommand).Execute(null);
            e.Handled = true;
            return;
        }

        e.Handled = Keyboard.Modifiers == ModifierKeys.None && model.TryApplyKey(e.Key);
    }

    private static bool IsInHandle(object? source)
    {
        var current = source as DependencyObject;

        while (current is not null and not ListBoxItem)
        {
            if (current is FrameworkElement { Name: HandleName })
            {
                return true;
            }

            current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
        }

        return false;
    }

    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        dragStart = e.GetPosition(RowList);
        dragArmed = IsInHandle(e.OriginalSource);
    }

    private void ClearDropTarget()
    {
        if (dropTarget is not null)
        {
            RebaseRowDrop.SetIsTarget(dropTarget, false);
            dropTarget = null;
        }
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        var item = ItemOf(e.OriginalSource);

        if (item == dropTarget)
        {
            return;
        }

        ClearDropTarget();

        if (item is not null)
        {
            RebaseRowDrop.SetIsTarget(item, true);
            dropTarget = item;
        }
    }

    private void OnDragLeave(object sender, DragEventArgs e)
    {
        ClearDropTarget();
    }

    private void OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!dragArmed || e.LeftButton != MouseButtonState.Pressed || Model is null)
        {
            return;
        }

        var offset = e.GetPosition(RowList) - dragStart;

        if (Math.Abs(offset.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(offset.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        dragArmed = false;

        if (ItemOf(e.OriginalSource) is { } item)
        {
            DragDrop.DoDragDrop(item, new DataObject(DragFormat, RowList.ItemContainerGenerator.IndexFromContainer(item)), DragDropEffects.Move);
        }
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        ClearDropTarget();

        if (Model is not { } model || !e.Data.GetDataPresent(DragFormat) || ItemOf(e.OriginalSource) is not { } target)
        {
            return;
        }

        model.MoveRow((int)e.Data.GetData(DragFormat)!, RowList.ItemContainerGenerator.IndexFromContainer(target));
    }
}
