using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using cGitDiff.Core.History;
using cGitDiff.Menus;

namespace cGitDiff.History;

public sealed partial class HistoryGlobalCanvas
{
    private const int WheelNotch = 120;

    private Point lastPoint;
    private Point pressPoint;
    private bool isPressed;
    private bool isDragging;
    private bool isDoubleClick;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        CaptureMouse();
        BeginPress(e.GetPosition(this), e.ClickCount);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        MovePointer(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);

        if (isPressed)
        {
            ReleaseMouseCapture();
            EndPress(e.GetPosition(this), Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
            e.Handled = true;
        }
    }

    /// <summary>The pointer went down; a click only counts when the pointer comes back up without having been dragged.</summary>
    internal void BeginPress(Point point, int clickCount)
    {
        pressPoint = point;
        lastPoint = point;
        isPressed = true;
        isDragging = false;
        isDoubleClick = clickCount == 2;
    }

    /// <summary>The pointer moved: it drags the map while pressed, otherwise it hovers.</summary>
    internal void MovePointer(Point point)
    {
        if (Model is null)
        {
            return;
        }

        if (isPressed)
        {
            DragTo(point);
            return;
        }

        UpdateHover(point);
    }

    /// <summary>The pointer came up: a press that was not a drag selects, compares or opens, and a drag never does.</summary>
    internal void EndPress(Point point, bool compare)
    {
        isPressed = false;
        Cursor = Model is { } pointed ? CursorFor(pointed.HitTest(point.X, point.Y)) : Cursors.Hand;

        if (!isDragging && Model is { } model)
        {
            HistoryGlobalHit hit = model.HitTest(point.X, point.Y);

            if (isDoubleClick)
            {
                model.DoubleClick(hit);
            }
            else
            {
                model.Click(hit, compare);
            }
        }

        isDragging = false;
    }

    /// <summary>A wheel step zooms around the pointer so the point under it stays put.</summary>
    internal void Wheel(Point point, int delta)
    {
        if (Model is not { } model)
        {
            return;
        }

        double factor = Math.Pow(HistoryGlobalMetrics.ZoomStep, (double)delta / WheelNotch);
        model.MarkUserMoved();
        model.HideTooltip();
        model.Camera.ZoomBy(factor, point.X, point.Y);
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);

        if (Model is not { } model)
        {
            return;
        }

        Point point = e.GetPosition(this);
        IReadOnlyList<MenuItemModel> items = model.BuildMenu(model.HitTest(point.X, point.Y));

        if (items.Count > 0)
        {
            ContextMenu menu = MenuBuilder.BuildContextMenu(items);
            menu.PlacementTarget = this;
            menu.Placement = PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        e.Handled = true;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        Wheel(e.GetPosition(this), e.Delta);
        e.Handled = true;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Model?.HideTooltip();
        SetHover(HistoryGlobalViewModel.NoRow);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        e.Handled = HandleKey(e.Key);
    }

    /// <summary>Runs the reaction of the map to a key and tells whether it handled the key.</summary>
    internal bool HandleKey(Key key)
    {
        if (Model is not { } model)
        {
            return false;
        }

        return key switch
        {
            Key.Left => Move(model, HistoryGlobalDirection.Older),
            Key.Right => Move(model, HistoryGlobalDirection.Newer),
            Key.Up => Move(model, HistoryGlobalDirection.LaneAbove),
            Key.Down => Move(model, HistoryGlobalDirection.LaneBelow),
            Key.OemPlus or Key.Add => Zoom(model, true),
            Key.OemMinus or Key.Subtract => Zoom(model, false),
            Key.Home => Refocus(model),
            _ => false,
        };
    }

    private static bool Move(HistoryGlobalViewModel model, HistoryGlobalDirection direction)
    {
        if (!model.IsReplaying)
        {
            model.MarkUserMoved();
        }

        model.MoveSelection(direction);
        return true;
    }

    private static bool Zoom(HistoryGlobalViewModel model, bool zoomIn)
    {
        model.MarkUserMoved();
        model.Camera.ZoomStep(zoomIn);
        return true;
    }

    private static bool Refocus(HistoryGlobalViewModel model)
    {
        model.CenterOnHead();
        return true;
    }

    private void DragTo(Point point)
    {
        if (!isDragging)
        {
            bool moved = Math.Abs(point.X - pressPoint.X) >= SystemParameters.MinimumHorizontalDragDistance
                || Math.Abs(point.Y - pressPoint.Y) >= SystemParameters.MinimumVerticalDragDistance;

            if (!moved)
            {
                return;
            }

            isDragging = true;
            Cursor = Cursors.SizeAll;
            Model?.HideTooltip();
            Model?.MarkUserMoved();
        }

        Model?.Camera.PanBy(point.X - lastPoint.X, point.Y - lastPoint.Y);
        lastPoint = point;
    }

    private void UpdateHover(Point point)
    {
        HistoryGlobalViewModel? model = Model;

        if (model is null)
        {
            return;
        }

        HistoryGlobalHit hit = model.HitTest(point.X, point.Y);
        Cursor = CursorFor(hit);
        SetHover(hit.Kind == HistoryGlobalHitKind.Node ? hit.Row : HistoryGlobalViewModel.NoRow);

        if (hit.Kind == HistoryGlobalHitKind.Node)
        {
            model.ShowTooltip(hit);
            return;
        }

        model.HideTooltip();
    }

    /// <summary>The map is a surface to grab; only a node or a pill under the pointer gets the plain arrow.</summary>
    private static Cursor CursorFor(HistoryGlobalHit hit)
    {
        return hit.Kind == HistoryGlobalHitKind.None ? Cursors.Hand : Cursors.Arrow;
    }
}
