using System.Windows;
using System.Windows.Controls;

namespace cGitDiff.Diff;

/// <summary>Lays out the path of the diff header, which holds the folder, the file name without its extension and the extension in that order; when it is short of room the folder gives way first, then the name is trimmed, and the extension never is.</summary>
public sealed class DiffHeaderPathTextPanel : Panel
{
    /// <summary>The folder is dropped when less than this is left for it, so no sliver of an ellipsis shows.</summary>
    public static readonly DependencyProperty MinFolderWidthProperty = DependencyProperty.Register(
        nameof(MinFolderWidth), typeof(double), typeof(DiffHeaderPathTextPanel), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private const int PartCount = 3;

    public double MinFolderWidth
    {
        get => (double)GetValue(MinFolderWidthProperty);
        set => SetValue(MinFolderWidthProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (InternalChildren.Count != PartCount)
        {
            throw new InvalidOperationException("The path text panel holds a folder, a file name and an extension, in that order.");
        }

        UIElement folder = InternalChildren[0];
        UIElement stem = InternalChildren[1];
        UIElement extension = InternalChildren[2];
        extension.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        stem.Measure(new Size(Math.Max(0, availableSize.Width - extension.DesiredSize.Width), availableSize.Height));
        double left = availableSize.Width - extension.DesiredSize.Width - stem.DesiredSize.Width;
        bool showsFolder = left >= MinFolderWidth;
        folder.Visibility = showsFolder ? Visibility.Visible : Visibility.Collapsed;
        folder.Measure(new Size(showsFolder ? left : 0, availableSize.Height));
        double height = InternalChildren.Cast<UIElement>().Select(child => child.DesiredSize.Height).Max();
        return new Size(InternalChildren.Cast<UIElement>().Sum(child => child.DesiredSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0;

        foreach (UIElement child in InternalChildren)
        {
            child.Arrange(new Rect(x, 0, child.DesiredSize.Width, finalSize.Height));
            x += child.DesiredSize.Width;
        }

        return finalSize;
    }
}
