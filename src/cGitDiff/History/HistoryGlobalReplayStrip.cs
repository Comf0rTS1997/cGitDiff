using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace cGitDiff.History;

/// <summary>Holds the replay control and lets only part of its width through, so the control slides out of the button as the reveal grows; it takes no room at all when not even Play fits.</summary>
public sealed class HistoryGlobalReplayStrip : Decorator
{
    private const double FullReveal = 1;

    public static readonly DependencyProperty RevealProperty = DependencyProperty.Register(
        nameof(Reveal),
        typeof(double),
        typeof(HistoryGlobalReplayStrip),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure, null, CoerceReveal));

    public static readonly DependencyProperty ClipOverscanProperty = DependencyProperty.Register(
        nameof(ClipOverscan),
        typeof(double),
        typeof(HistoryGlobalReplayStrip),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsArrange));

    private bool isGivingWay;

    public HistoryGlobalReplayStrip()
    {
        ClipToBounds = true;
    }

    /// <summary>How much of the control's width shows, from 0 (closed) to 1 (open).</summary>
    public double Reveal
    {
        get => (double)GetValue(RevealProperty);
        set => SetValue(RevealProperty, value);
    }

    /// <summary>How far above and below the strip the clip reaches, so the shadow of the control is not cut off.</summary>
    public double ClipOverscan
    {
        get => (double)GetValue(ClipOverscanProperty);
        set => SetValue(ClipOverscanProperty, value);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is not { } child)
        {
            return default;
        }

        child.Measure(constraint);
        isGivingWay = child is Border { Child: HistoryGlobalReplayRow { IsFitting: false } };
        return isGivingWay ? default : new Size(child.DesiredSize.Width * Reveal, child.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        Child?.Arrange(new Rect(0, 0, Child.DesiredSize.Width, arrangeSize.Height));
        return arrangeSize;
    }

    protected override Geometry? GetLayoutClip(Size layoutSlotSize)
    {
        if (Reveal >= FullReveal && !isGivingWay)
        {
            return null;
        }

        return new RectangleGeometry(new Rect(0, -ClipOverscan, RenderSize.Width, RenderSize.Height + (2 * ClipOverscan)));
    }

    private static object CoerceReveal(DependencyObject element, object value)
    {
        return Math.Clamp((double)value, 0.0, FullReveal);
    }
}
