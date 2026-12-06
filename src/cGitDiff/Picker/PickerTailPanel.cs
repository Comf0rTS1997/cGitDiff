using System.Windows;
using System.Windows.Controls;

namespace cGitDiff.Picker;

/// <summary>Lays out two children side by side where the first shrinks and the second always keeps its full width.</summary>
public sealed class PickerTailPanel : Panel
{
    private const int HeadIndex = 0;
    private const int TailIndex = 1;
    private const int ChildCount = 2;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (InternalChildren.Count != ChildCount)
        {
            return default;
        }

        var head = InternalChildren[HeadIndex];
        var tail = InternalChildren[TailIndex];
        tail.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        var headRoom = Math.Max(0, availableSize.Width - tail.DesiredSize.Width);
        head.Measure(new Size(headRoom, availableSize.Height));
        return new Size(head.DesiredSize.Width + tail.DesiredSize.Width, Math.Max(head.DesiredSize.Height, tail.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (InternalChildren.Count != ChildCount)
        {
            return finalSize;
        }

        var head = InternalChildren[HeadIndex];
        var tail = InternalChildren[TailIndex];
        head.Arrange(new Rect(0, 0, head.DesiredSize.Width, finalSize.Height));
        tail.Arrange(new Rect(head.DesiredSize.Width, 0, tail.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }
}
