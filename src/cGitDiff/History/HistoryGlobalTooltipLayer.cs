using System.Windows;
using System.Windows.Controls;
using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>Lays the map's tooltip out around its node inside the map's own visual tree, so it can neither take the mouse from the map nor leave it.</summary>
public sealed class HistoryGlobalTooltipLayer : Panel
{
    public static readonly DependencyProperty AnchorXProperty = DependencyProperty.Register(
        nameof(AnchorX),
        typeof(double),
        typeof(HistoryGlobalTooltipLayer),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty AnchorTopProperty = DependencyProperty.Register(
        nameof(AnchorTop),
        typeof(double),
        typeof(HistoryGlobalTooltipLayer),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty AnchorBottomProperty = DependencyProperty.Register(
        nameof(AnchorBottom),
        typeof(double),
        typeof(HistoryGlobalTooltipLayer),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsArrange));

    private static readonly Size Unconstrained = new(double.PositiveInfinity, double.PositiveInfinity);

    /// <summary>The horizontal centre of the node the tooltip hangs on.</summary>
    public double AnchorX
    {
        get => (double)GetValue(AnchorXProperty);
        set => SetValue(AnchorXProperty, value);
    }

    /// <summary>The top edge of the node the tooltip hangs on.</summary>
    public double AnchorTop
    {
        get => (double)GetValue(AnchorTopProperty);
        set => SetValue(AnchorTopProperty, value);
    }

    /// <summary>The bottom edge of the node, where the tooltip goes when there is no room above.</summary>
    public double AnchorBottom
    {
        get => (double)GetValue(AnchorBottomProperty);
        set => SetValue(AnchorBottomProperty, value);
    }

    // The tooltip takes its natural size while the layer claims no more than its cell offers, so it never pushes the map bigger.
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(Unconstrained);
        }

        return new Size(Offered(availableSize.Width), Offered(availableSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (UIElement child in InternalChildren)
        {
            Size size = child.DesiredSize;
            (double x, double y) = HistoryGlobalTooltipPlacement.Place(size.Width, size.Height, finalSize.Width, finalSize.Height, AnchorX, AnchorTop, AnchorBottom);
            child.Arrange(new Rect(new Point(x, y), size));
        }

        return finalSize;
    }

    private static double Offered(double length)
    {
        return double.IsInfinity(length) ? 0 : length;
    }
}
