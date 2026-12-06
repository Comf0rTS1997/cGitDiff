using System.Windows;
using System.Windows.Controls;

namespace cGitDiff.Diff;

/// <summary>Lays the children of the diff header out in a row and, when they do not fit, narrows only the child that opts in, so a long path gives way before the badge and the counts.</summary>
public sealed class DiffHeaderPathPanel : Panel
{
    public static readonly DependencyProperty IsShrinkableProperty = DependencyProperty.RegisterAttached(
        "IsShrinkable", typeof(bool), typeof(DiffHeaderPathPanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static bool GetIsShrinkable(DependencyObject element)
    {
        return (bool)element.GetValue(IsShrinkableProperty);
    }

    public static void SetIsShrinkable(DependencyObject element, bool value)
    {
        element.SetValue(IsShrinkableProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        }

        NarrowTheShrinkableChild(availableSize);
        return new Size(Math.Min(WidthOfChildren(), availableSize.Width), InternalChildren.Cast<UIElement>().Select(child => child.DesiredSize.Height).DefaultIfEmpty(0).Max());
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0;

        foreach (UIElement child in InternalChildren)
        {
            double width = Math.Min(child.DesiredSize.Width, Math.Max(0, finalSize.Width - x));
            child.Arrange(new Rect(x, 0, width, finalSize.Height));
            x += width;
        }

        return finalSize;
    }

    private double WidthOfChildren()
    {
        return InternalChildren.Cast<UIElement>().Sum(child => child.DesiredSize.Width);
    }

    private void NarrowTheShrinkableChild(Size availableSize)
    {
        double overflow = WidthOfChildren() - availableSize.Width;

        if (overflow <= 0 || double.IsInfinity(availableSize.Width))
        {
            return;
        }

        UIElement? shrinkable = InternalChildren.Cast<UIElement>().FirstOrDefault(GetIsShrinkableOf);

        if (shrinkable is not null)
        {
            shrinkable.Measure(new Size(Math.Max(0, shrinkable.DesiredSize.Width - overflow), availableSize.Height));
        }
    }

    private static bool GetIsShrinkableOf(UIElement element)
    {
        return GetIsShrinkable(element);
    }
}
