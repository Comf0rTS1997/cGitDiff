using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using cGitDiff.Themes;

namespace cGitDiff.Palette;

/// <summary>The palette drawn over the dimmed window; it grows out of its anchor on open, focuses the query box, gives the focus back on close and keeps the chosen row visible.</summary>
public partial class PaletteOverlay : UserControl
{
    private const string CardWidthKey = "PaletteWidth";
    private const string FallbackMarginKey = "PaletteMargin";
    private const string EdgeKey = "SpaceMd";
    private const string AnchorRadiusKey = "RRadius";
    private const string ShadowKey = "ShadowDlgEffect";
    private const string GrowDurationKey = "PaletteGrowDuration";
    private const string GrowEaseKey = "PaletteGrowEase";
    private const string ContentFadeDurationKey = "PaletteContentFadeDuration";
    private const string ScrimFadeDurationKey = "PaletteScrimFadeDuration";
    private const string FadeEaseKey = "PaletteFadeEase";
    private const string EnterDurationKey = "PaletteEnterDuration";
    private const string EnterOffsetKey = "PaletteEnterOffset";
    private const double Hidden = 0;
    private const double Shown = 1;
    private const double NoShift = 0;
    private const double Ungrown = 0;
    private const double FullyGrown = 1;

    /// <summary>How far the card has grown out of the anchor's box, from 0 to 1; only the opening animation moves it off 1.</summary>
    internal static readonly DependencyProperty GrowthProperty = DependencyProperty.Register(
        nameof(Growth),
        typeof(double),
        typeof(PaletteOverlay),
        new PropertyMetadata(FullyGrown, OnGrowthChanged));

    private readonly RectangleGeometry cardClip = new();
    private IInputElement? previousFocus;
    private PalettePlacement? placed;
    private PaletteOutline growsFrom;
    private bool growsOnPlace = true;

    public PaletteOverlay()
    {
        InitializeComponent();
        IsVisibleChanged += OnVisibleChanged;
    }

    /// <summary>The search box the card grows out of; without one laid out in the same window the card opens centred at its full width.</summary>
    public FrameworkElement? Anchor { get; set; }

    private double Growth => (double)GetValue(GrowthProperty);

    /// <summary>Each time the palette is hidden, its next opening grows out of the anchor again.</summary>
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == VisibilityProperty && !Equals(e.NewValue, Visibility.Visible))
        {
            growsOnPlace = true;
            placed = null;
        }
    }

    /// <summary>The card is placed here, where the anchor has its final place, so a new size of the window moves it in the same pass.</summary>
    protected override Size ArrangeOverride(Size arrangeBounds)
    {
        Place(arrangeBounds);
        return base.ArrangeOverride(arrangeBounds);
    }

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
        {
            previousFocus = Keyboard.FocusedElement;
            Dispatcher.BeginInvoke(FocusQuery);
            return;
        }

        previousFocus?.Focus();
        previousFocus = null;
    }

    private void FocusQuery()
    {
        QueryBox.Focus();
        QueryBox.CaretIndex = QueryBox.Text.Length;
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Results.SelectedItem is { } selected)
        {
            Results.ScrollIntoView(selected);
        }
    }

    // Only the first placement after opening grows; a later one, after a resize, moves the card straight to its new place.
    private void Place(Size overlay)
    {
        var placement = PlacementIn(overlay);
        if (placement == placed)
        {
            return;
        }

        var opens = growsOnPlace && MotionScope.GetAnimationsOn(this);
        growsOnPlace = false;
        placed = placement;
        Card.Margin = new Thickness(placement.Left, placement.Top, 0, 0);
        Card.Width = placement.Width;
        StopOpening();
        if (!opens)
        {
            return;
        }

        if (placement.From is { } box)
        {
            Grow(box);
            return;
        }

        Enter();
    }

    private PalettePlacement PlacementIn(Size overlay)
    {
        var cardWidth = (double)FindResource(CardWidthKey);
        var edge = (double)FindResource(EdgeKey);
        if (AnchorBounds() is not { } anchor)
        {
            var top = ((Thickness)FindResource(FallbackMarginKey)).Top;
            return PalettePlacement.Centered(overlay, cardWidth, top, edge);
        }

        // The query bar's middle, so the bar and the box share a centre line.
        var queryCenter = Card.BorderThickness.Top + (QueryBox.Height / 2);
        return PalettePlacement.Anchored(overlay, anchor, cardWidth, queryCenter, edge);
    }

    // A box squeezed to nothing, or one in another window, leaves the card centred.
    private Rect? AnchorBounds()
    {
        if (Anchor is not { Visibility: Visibility.Visible, ActualWidth: > 0 } anchor || anchor.FindCommonVisualAncestor(this) is null)
        {
            return null;
        }

        return new Rect(anchor.TranslatePoint(new Point(0, 0), this), anchor.RenderSize);
    }

    // The card keeps its final layout and only its clip moves, so no frame of the growth measures or arranges the rows again.
    private void Grow(Rect box)
    {
        growsFrom = new PaletteOutline(box, ((CornerRadius)FindResource(AnchorRadiusKey)).TopLeft);
        CastShadow(CardFrame, Card);
        Start(this, GrowthProperty, Opening(Ungrown, FullyGrown, GrowDurationKey, GrowEaseKey));
        Start(CardContent, OpacityProperty, Opening(Hidden, Shown, ContentFadeDurationKey, FadeEaseKey));
        DimWindow();
    }

    private void Enter()
    {
        Start(Card, OpacityProperty, Opening(Hidden, Shown, EnterDurationKey, FadeEaseKey));
        Start(CardShift, TranslateTransform.YProperty, Opening((double)FindResource(EnterOffsetKey), NoShift, EnterDurationKey, GrowEaseKey));
        DimWindow();
    }

    private void DimWindow()
    {
        Start(Scrim, OpacityProperty, Opening(Hidden, Shown, ScrimFadeDurationKey, FadeEaseKey));
    }

    // The card is placed during layout, after this frame's animations have ticked, so without the seek the first frame would show the open card.
    private static void Start(IAnimatable target, DependencyProperty property, AnimationTimeline animation)
    {
        var clock = animation.CreateClock();
        target.ApplyAnimationClock(property, clock);
        clock.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
    }

    private void StopOpening()
    {
        BeginAnimation(GrowthProperty, null);
        CardContent.BeginAnimation(OpacityProperty, null);
        Card.BeginAnimation(OpacityProperty, null);
        CardShift.BeginAnimation(TranslateTransform.YProperty, null);
        Scrim.BeginAnimation(OpacityProperty, null);
    }

    private DoubleAnimation Opening(double from, double to, string durationKey, string easeKey)
    {
        return new DoubleAnimation(from, to, (Duration)FindResource(durationKey))
        {
            EasingFunction = (IEasingFunction)FindResource(easeKey),
            FillBehavior = FillBehavior.Stop,
        };
    }

    private static void OnGrowthChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        var overlay = (PaletteOverlay)element;
        overlay.ShowGrowth(overlay.Growth);
    }

    // Runs every frame of the growth with the card's current size, so rows that arrive meanwhile are grown into too; the whole card needs no clip, so it ends crisp.
    private void ShowGrowth(double growth)
    {
        if (growth >= FullyGrown)
        {
            Card.Clip = null;
            CastShadow(Card, CardFrame);
            return;
        }

        var whole = new PaletteOutline(new Rect(Card.RenderSize), Card.CornerRadius.TopLeft);
        var shown = PaletteOutline.Between(growsFrom, whole, growth);
        cardClip.Rect = shown.Bounds;
        cardClip.RadiusX = shown.Radius;
        cardClip.RadiusY = shown.Radius;
        Card.Clip = cardClip;
    }

    // Only one of the two casts the shadow at a time, so it never doubles; both cast the same shadow once the card is whole.
    private static void CastShadow(FrameworkElement caster, FrameworkElement other)
    {
        caster.SetResourceReference(EffectProperty, ShadowKey);
        other.ClearValue(EffectProperty);
    }
}
