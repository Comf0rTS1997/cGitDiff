using System.Windows;
using System.Windows.Controls;

namespace cGitDiff.History;

/// <summary>What a child of the replay row is, which decides how the row shares its width.</summary>
public enum HistoryGlobalReplayRole
{
    Play,
    Bar,
    Speed,
    Text,
}

/// <summary>Lays the replay control out in one line: when the room runs short the position bar shrinks to its minimum first, then the position text goes.</summary>
public sealed class HistoryGlobalReplayRow : Panel
{
    private const double Half = 2;

    public static readonly DependencyProperty RoleProperty = DependencyProperty.RegisterAttached(
        "Role",
        typeof(HistoryGlobalReplayRole),
        typeof(HistoryGlobalReplayRow),
        new FrameworkPropertyMetadata(HistoryGlobalReplayRole.Play, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static readonly DependencyProperty BarWidthProperty = DependencyProperty.Register(
        nameof(BarWidth),
        typeof(double),
        typeof(HistoryGlobalReplayRow),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty BarMinWidthProperty = DependencyProperty.Register(
        nameof(BarMinWidth),
        typeof(double),
        typeof(HistoryGlobalReplayRow),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
        nameof(Spacing),
        typeof(double),
        typeof(HistoryGlobalReplayRow),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>The width the position bar takes when there is room.</summary>
    public double BarWidth
    {
        get => (double)GetValue(BarWidthProperty);
        set => SetValue(BarWidthProperty, value);
    }

    /// <summary>The width the position bar keeps until the position text has gone.</summary>
    public double BarMinWidth
    {
        get => (double)GetValue(BarMinWidthProperty);
        set => SetValue(BarMinWidthProperty, value);
    }

    /// <summary>The gap between two neighbours.</summary>
    public double Spacing
    {
        get => (double)GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    /// <summary>False while the room is smaller than the Play button, which is when the whole control has to give way.</summary>
    internal bool IsFitting { get; private set; } = true;

    public static HistoryGlobalReplayRole GetRole(DependencyObject element)
    {
        return (HistoryGlobalReplayRole)element.GetValue(RoleProperty);
    }

    public static void SetRole(DependencyObject element, HistoryGlobalReplayRole value)
    {
        element.SetValue(RoleProperty, value);
    }

    /// <summary>What the row shows for a given room: Play always, then the bar, the speed and the text, each whole or not at all; pure so the rule can be read and tested apart from layout.</summary>
    internal static RowShare Distribute(double available, double play, double speed, double text, double barWidth, double barMinWidth, double spacing)
    {
        double withText = play + spacing + spacing + speed + spacing + text;
        double withSpeed = play + spacing + spacing + speed;
        double withBar = play + spacing;

        if (available - withText >= barMinWidth)
        {
            return new RowShare(Math.Min(barWidth, available - withText), true, true);
        }

        if (available - withSpeed >= barMinWidth)
        {
            return new RowShare(Math.Min(barWidth, available - withSpeed), false, true);
        }

        if (available - withBar >= barMinWidth)
        {
            return new RowShare(Math.Min(barWidth, available - withBar), false, false);
        }

        return new RowShare(0, false, false);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        Parts parts = Find();
        parts.MeasureFixed();
        RowShare share = Distribute(constraint.Width, parts.Play.Width, parts.Speed.Width, parts.Text.Width, BarWidth, BarMinWidth, Spacing);
        parts.MeasureBar(share.Bar);
        IsFitting = constraint.Width >= parts.Play.Width;
        double width = parts.Play.Width
            + (share.ShowsBar ? Spacing + share.Bar : 0)
            + (share.ShowsSpeed ? Spacing + parts.Speed.Width : 0)
            + (share.ShowsText ? Spacing + parts.Text.Width : 0);
        return new Size(width, parts.Height);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        Parts parts = Find();
        RowShare share = Distribute(arrangeSize.Width, parts.Play.Width, parts.Speed.Width, parts.Text.Width, BarWidth, BarMinWidth, Spacing);
        double x = parts.ArrangeAt(parts.PlayElement, 0, arrangeSize.Height, parts.Play.Width) + Spacing;
        x += parts.ArrangeAt(parts.BarElement, x, arrangeSize.Height, share.Bar) + (share.ShowsBar ? Spacing : 0);
        x += parts.ArrangeAt(parts.SpeedElement, x, arrangeSize.Height, share.ShowsSpeed ? parts.Speed.Width : 0) + (share.ShowsSpeed ? Spacing : 0);
        parts.ArrangeAt(parts.TextElement, x, arrangeSize.Height, share.ShowsText ? parts.Text.Width : 0);
        return arrangeSize;
    }

    /// <summary>The widths the row gives its parts; a part with no width is not shown.</summary>
    internal readonly record struct RowShare(double Bar, bool ShowsText, bool ShowsSpeed)
    {
        public bool ShowsBar => Bar > 0;
    }

    private Parts Find()
    {
        var parts = new Parts();

        foreach (UIElement child in InternalChildren)
        {
            parts.Assign(GetRole(child), child);
        }

        return parts;
    }

    private sealed class Parts
    {
        public UIElement? PlayElement { get; private set; }

        public UIElement? BarElement { get; private set; }

        public UIElement? SpeedElement { get; private set; }

        public UIElement? TextElement { get; private set; }

        public Size Play => PlayElement?.DesiredSize ?? default;

        public Size Speed => SpeedElement?.DesiredSize ?? default;

        public Size Text => TextElement?.DesiredSize ?? default;

        public double Height => Math.Max(Math.Max(Play.Height, BarElement?.DesiredSize.Height ?? 0), Math.Max(Speed.Height, Text.Height));

        public void Assign(HistoryGlobalReplayRole role, UIElement element)
        {
            switch (role)
            {
                case HistoryGlobalReplayRole.Play:
                    PlayElement = element;
                    break;
                case HistoryGlobalReplayRole.Bar:
                    BarElement = element;
                    break;
                case HistoryGlobalReplayRole.Speed:
                    SpeedElement = element;
                    break;
                default:
                    TextElement = element;
                    break;
            }
        }

        public void MeasureFixed()
        {
            var open = new Size(double.PositiveInfinity, double.PositiveInfinity);
            PlayElement?.Measure(open);
            SpeedElement?.Measure(open);
            TextElement?.Measure(open);
        }

        public void MeasureBar(double width)
        {
            BarElement?.Measure(new Size(width, double.PositiveInfinity));
        }

        public double ArrangeAt(UIElement? element, double x, double height, double width)
        {
            if (element is null)
            {
                return 0;
            }

            double childHeight = Math.Min(element.DesiredSize.Height, height);
            element.Arrange(new Rect(x, (height - childHeight) / Half, width, childHeight));
            return width;
        }
    }
}
