using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace cGitDiff.Stash;

/// <summary>One row of the list as a strip of paper: its picture on a sheet, folded and turned by transforms and opacity only.</summary>
internal sealed class StashTossTile
{
    private const string PaperBrushKey = "CardSolidBrush";
    private const string EdgeBrushKey = "T3Brush";
    private const string EdgeThicknessKey = "StrokeAll";
    private const string RadiusKey = "RRadius";
    private readonly ScaleTransform fold = new();
    private readonly RotateTransform turn = new();
    private readonly TranslateTransform shift = new();

    public StashTossTile(BitmapSource picture, Rect bounds)
    {
        Bounds = bounds;
        Paper = new Border { IsHitTestVisible = false, Opacity = 0 };
        Picture = new Image { Source = picture, Stretch = Stretch.Fill, IsHitTestVisible = false };
        Element = new Grid { Width = bounds.Width, Height = bounds.Height, IsHitTestVisible = false };
        Element.Children.Add(Paper);
        Element.Children.Add(Picture);
        Paper.SetResourceReference(Border.BackgroundProperty, PaperBrushKey);
        Paper.SetResourceReference(Border.BorderBrushProperty, EdgeBrushKey);
        Paper.SetResourceReference(Border.BorderThicknessProperty, EdgeThicknessKey);
        Paper.SetResourceReference(Border.CornerRadiusProperty, RadiusKey);
        RenderOptions.SetBitmapScalingMode(Element, BitmapScalingMode.HighQuality);
        Canvas.SetLeft(Element, bounds.Left);
        Canvas.SetTop(Element, bounds.Top);
        fold.CenterX = bounds.Width * StashTossMotion.Half;
        fold.CenterY = bounds.Height * StashTossMotion.Half;
        turn.CenterX = fold.CenterX;
        turn.CenterY = fold.CenterY;
        var group = new TransformGroup();
        group.Children.Add(fold);
        group.Children.Add(turn);
        group.Children.Add(shift);
        Element.RenderTransform = group;
    }

    public Grid Element { get; }

    /// <summary>The sheet of paper under the picture, which shows only as the row folds so the first frame is the row itself.</summary>
    public Border Paper { get; }

    public Image Picture { get; }

    /// <summary>Where the row was, in the space of the overlay.</summary>
    public Rect Bounds { get; }

    public Point Center => new(Bounds.Left + (Bounds.Width * StashTossMotion.Half), Bounds.Top + (Bounds.Height * StashTossMotion.Half));

    public static StashTossTile Of(StashTossSourceRow row, Visual overlay)
    {
        Rect bounds = row.Element.TransformToVisual(overlay).TransformBounds(row.Visible);
        return new StashTossTile(StashTossSnapshot.Capture(row.Element, row.Visible), bounds);
    }

    public void Apply(StashTossTilePose pose)
    {
        fold.ScaleX = pose.ScaleX;
        fold.ScaleY = pose.ScaleY;
        turn.Angle = pose.Angle;
        shift.X = pose.OffsetX;
        shift.Y = pose.OffsetY;
        Element.Opacity = pose.Opacity;
        Paper.Opacity = pose.PaperOpacity;
    }
}
