using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace cGitDiff.Changes;

/// <summary>The picture of a moving row on a card that hides the rows it passes over, moved by a transform and faded by opacity only.</summary>
internal sealed class ChangesSlideGhost
{
    private const string CardBrushKey = "CardSolidBrush";
    private const string EdgeBrushKey = "StrokeBrush";
    private const string EdgeThicknessKey = "StrokeAll";
    private const string RadiusKey = "RRadius";
    private readonly TranslateTransform shift = new();
    private readonly Border card = new() { IsHitTestVisible = false };

    public ChangesSlideGhost(BitmapSource picture, Rect bounds)
    {
        Bounds = bounds;
        card.SetResourceReference(Border.BackgroundProperty, CardBrushKey);
        card.SetResourceReference(Border.BorderBrushProperty, EdgeBrushKey);
        card.SetResourceReference(Border.BorderThicknessProperty, EdgeThicknessKey);
        card.SetResourceReference(Border.CornerRadiusProperty, RadiusKey);
        Element = new Grid { Width = bounds.Width, Height = bounds.Height, IsHitTestVisible = false, RenderTransform = shift };
        Element.Children.Add(card);
        Element.Children.Add(new Image { Source = picture, Stretch = Stretch.Fill, IsHitTestVisible = false });
        Canvas.SetLeft(Element, bounds.Left);
        Canvas.SetTop(Element, bounds.Top);
    }

    public Grid Element { get; }

    /// <summary>Where the row was, in the space of the overlay.</summary>
    public Rect Bounds { get; }

    /// <summary>Where the ghost shows now, in the space of the overlay.</summary>
    public Point Position => new(Bounds.Left + shift.X, Bounds.Top + shift.Y);

    public void Apply(ChangesSlidePose pose)
    {
        shift.X = pose.OffsetX;
        shift.Y = pose.OffsetY;
        Element.Opacity = pose.Opacity;
        card.Opacity = pose.CardOpacity;
    }
}
