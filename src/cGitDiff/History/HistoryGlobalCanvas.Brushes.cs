using System.Windows;
using System.Windows.Media;

namespace cGitDiff.History;

public sealed partial class HistoryGlobalCanvas
{
    public static readonly DependencyProperty DefaultBrushProperty = RegisterBrush(nameof(DefaultBrush));
    public static readonly DependencyProperty CurrentBrushProperty = RegisterBrush(nameof(CurrentBrush));
    public static readonly DependencyProperty OtherBrushProperty = RegisterBrush(nameof(OtherBrush));
    public static readonly DependencyProperty StashBrushProperty = RegisterBrush(nameof(StashBrush));
    public static readonly DependencyProperty LostBrushProperty = RegisterBrush(nameof(LostBrush));
    public static readonly DependencyProperty UncommittedBrushProperty = RegisterBrush(nameof(UncommittedBrush));
    public static readonly DependencyProperty SearchHitBrushProperty = RegisterBrush(nameof(SearchHitBrush));
    public static readonly DependencyProperty BisectRangeBrushProperty = RegisterBrush(nameof(BisectRangeBrush));
    public static readonly DependencyProperty NodeFillBrushProperty = RegisterBrush(nameof(NodeFillBrush));
    public static readonly DependencyProperty PillAccentBrushProperty = RegisterBrush(nameof(PillAccentBrush));
    public static readonly DependencyProperty PillSoftAccentBrushProperty = RegisterBrush(nameof(PillSoftAccentBrush));
    public static readonly DependencyProperty PillNeutralBrushProperty = RegisterBrush(nameof(PillNeutralBrush));
    public static readonly DependencyProperty PillStrokeBrushProperty = RegisterBrush(nameof(PillStrokeBrush));
    public static readonly DependencyProperty PillWarningFillBrushProperty = RegisterBrush(nameof(PillWarningFillBrush));
    public static readonly DependencyProperty PillWarningTextBrushProperty = RegisterBrush(nameof(PillWarningTextBrush));
    public static readonly DependencyProperty PillAccentTextBrushProperty = RegisterBrush(nameof(PillAccentTextBrush));
    public static readonly DependencyProperty PillStashFillBrushProperty = RegisterBrush(nameof(PillStashFillBrush));
    public static readonly DependencyProperty PillUncommittedFillBrushProperty = RegisterBrush(nameof(PillUncommittedFillBrush));
    public static readonly DependencyProperty TextOnAccentBrushProperty = RegisterBrush(nameof(TextOnAccentBrush));
    public static readonly DependencyProperty TextSecondaryBrushProperty = RegisterBrush(nameof(TextSecondaryBrush));
    public static readonly DependencyProperty SelectionBrushProperty = RegisterBrush(nameof(SelectionBrush));
    public static readonly DependencyProperty ComparisonBrushProperty = RegisterBrush(nameof(ComparisonBrush));
    public static readonly DependencyProperty BisectGoodFillBrushProperty = RegisterBrush(nameof(BisectGoodFillBrush));
    public static readonly DependencyProperty BisectGoodTextBrushProperty = RegisterBrush(nameof(BisectGoodTextBrush));
    public static readonly DependencyProperty BisectBadFillBrushProperty = RegisterBrush(nameof(BisectBadFillBrush));
    public static readonly DependencyProperty BisectBadTextBrushProperty = RegisterBrush(nameof(BisectBadTextBrush));
    public static readonly DependencyProperty BisectTestingFillBrushProperty = RegisterBrush(nameof(BisectTestingFillBrush));
    public static readonly DependencyProperty BisectTestingTextBrushProperty = RegisterBrush(nameof(BisectTestingTextBrush));
    public static readonly DependencyProperty BisectSkippedFillBrushProperty = RegisterBrush(nameof(BisectSkippedFillBrush));
    public static readonly DependencyProperty BisectSkippedTextBrushProperty = RegisterBrush(nameof(BisectSkippedTextBrush));

    public Brush? DefaultBrush
    {
        get => (Brush?)GetValue(DefaultBrushProperty);
        set => SetValue(DefaultBrushProperty, value);
    }

    public Brush? CurrentBrush
    {
        get => (Brush?)GetValue(CurrentBrushProperty);
        set => SetValue(CurrentBrushProperty, value);
    }

    public Brush? OtherBrush
    {
        get => (Brush?)GetValue(OtherBrushProperty);
        set => SetValue(OtherBrushProperty, value);
    }

    public Brush? StashBrush
    {
        get => (Brush?)GetValue(StashBrushProperty);
        set => SetValue(StashBrushProperty, value);
    }

    public Brush? LostBrush
    {
        get => (Brush?)GetValue(LostBrushProperty);
        set => SetValue(LostBrushProperty, value);
    }

    public Brush? UncommittedBrush
    {
        get => (Brush?)GetValue(UncommittedBrushProperty);
        set => SetValue(UncommittedBrushProperty, value);
    }

    public Brush? SearchHitBrush
    {
        get => (Brush?)GetValue(SearchHitBrushProperty);
        set => SetValue(SearchHitBrushProperty, value);
    }

    public Brush? BisectRangeBrush
    {
        get => (Brush?)GetValue(BisectRangeBrushProperty);
        set => SetValue(BisectRangeBrushProperty, value);
    }

    public Brush? NodeFillBrush
    {
        get => (Brush?)GetValue(NodeFillBrushProperty);
        set => SetValue(NodeFillBrushProperty, value);
    }

    public Brush? PillAccentBrush
    {
        get => (Brush?)GetValue(PillAccentBrushProperty);
        set => SetValue(PillAccentBrushProperty, value);
    }

    public Brush? PillSoftAccentBrush
    {
        get => (Brush?)GetValue(PillSoftAccentBrushProperty);
        set => SetValue(PillSoftAccentBrushProperty, value);
    }

    public Brush? PillNeutralBrush
    {
        get => (Brush?)GetValue(PillNeutralBrushProperty);
        set => SetValue(PillNeutralBrushProperty, value);
    }

    public Brush? PillStrokeBrush
    {
        get => (Brush?)GetValue(PillStrokeBrushProperty);
        set => SetValue(PillStrokeBrushProperty, value);
    }

    public Brush? PillWarningFillBrush
    {
        get => (Brush?)GetValue(PillWarningFillBrushProperty);
        set => SetValue(PillWarningFillBrushProperty, value);
    }

    public Brush? PillWarningTextBrush
    {
        get => (Brush?)GetValue(PillWarningTextBrushProperty);
        set => SetValue(PillWarningTextBrushProperty, value);
    }

    public Brush? TextOnAccentBrush
    {
        get => (Brush?)GetValue(TextOnAccentBrushProperty);
        set => SetValue(TextOnAccentBrushProperty, value);
    }

    public Brush? PillAccentTextBrush
    {
        get => (Brush?)GetValue(PillAccentTextBrushProperty);
        set => SetValue(PillAccentTextBrushProperty, value);
    }

    public Brush? PillStashFillBrush
    {
        get => (Brush?)GetValue(PillStashFillBrushProperty);
        set => SetValue(PillStashFillBrushProperty, value);
    }

    public Brush? PillUncommittedFillBrush
    {
        get => (Brush?)GetValue(PillUncommittedFillBrushProperty);
        set => SetValue(PillUncommittedFillBrushProperty, value);
    }

    public Brush? TextSecondaryBrush
    {
        get => (Brush?)GetValue(TextSecondaryBrushProperty);
        set => SetValue(TextSecondaryBrushProperty, value);
    }

    public Brush? SelectionBrush
    {
        get => (Brush?)GetValue(SelectionBrushProperty);
        set => SetValue(SelectionBrushProperty, value);
    }

    public Brush? ComparisonBrush
    {
        get => (Brush?)GetValue(ComparisonBrushProperty);
        set => SetValue(ComparisonBrushProperty, value);
    }

    public Brush? BisectGoodFillBrush
    {
        get => (Brush?)GetValue(BisectGoodFillBrushProperty);
        set => SetValue(BisectGoodFillBrushProperty, value);
    }

    public Brush? BisectGoodTextBrush
    {
        get => (Brush?)GetValue(BisectGoodTextBrushProperty);
        set => SetValue(BisectGoodTextBrushProperty, value);
    }

    public Brush? BisectBadFillBrush
    {
        get => (Brush?)GetValue(BisectBadFillBrushProperty);
        set => SetValue(BisectBadFillBrushProperty, value);
    }

    public Brush? BisectBadTextBrush
    {
        get => (Brush?)GetValue(BisectBadTextBrushProperty);
        set => SetValue(BisectBadTextBrushProperty, value);
    }

    public Brush? BisectTestingFillBrush
    {
        get => (Brush?)GetValue(BisectTestingFillBrushProperty);
        set => SetValue(BisectTestingFillBrushProperty, value);
    }

    public Brush? BisectTestingTextBrush
    {
        get => (Brush?)GetValue(BisectTestingTextBrushProperty);
        set => SetValue(BisectTestingTextBrushProperty, value);
    }

    public Brush? BisectSkippedFillBrush
    {
        get => (Brush?)GetValue(BisectSkippedFillBrushProperty);
        set => SetValue(BisectSkippedFillBrushProperty, value);
    }

    public Brush? BisectSkippedTextBrush
    {
        get => (Brush?)GetValue(BisectSkippedTextBrushProperty);
        set => SetValue(BisectSkippedTextBrushProperty, value);
    }

    private static DependencyProperty RegisterBrush(string name)
    {
        return DependencyProperty.Register(name, typeof(Brush), typeof(HistoryGlobalCanvas), new FrameworkPropertyMetadata(null, OnBrushChanged));
    }

    private static void OnBrushChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((HistoryGlobalCanvas)sender).InvalidatePalette();
    }

    private HistoryGlobalBrushes CurrentBrushes()
    {
        return new HistoryGlobalBrushes
        {
            Default = DefaultBrush,
            Current = CurrentBrush,
            Other = OtherBrush,
            Stash = StashBrush,
            Lost = LostBrush,
            Uncommitted = UncommittedBrush,
            SearchHit = SearchHitBrush,
            BisectRange = BisectRangeBrush,
            NodeFill = NodeFillBrush,
            PillAccent = PillAccentBrush,
            PillSoftAccent = PillSoftAccentBrush,
            PillNeutral = PillNeutralBrush,
            PillStroke = PillStrokeBrush,
            PillWarningFill = PillWarningFillBrush,
            PillWarningText = PillWarningTextBrush,
            TextOnAccent = TextOnAccentBrush,
            PillAccentText = PillAccentTextBrush,
            PillStashFill = PillStashFillBrush,
            PillUncommittedFill = PillUncommittedFillBrush,
            TextSecondary = TextSecondaryBrush,
            Selection = SelectionBrush,
            Comparison = ComparisonBrush,
            BisectGoodFill = BisectGoodFillBrush,
            BisectGoodText = BisectGoodTextBrush,
            BisectBadFill = BisectBadFillBrush,
            BisectBadText = BisectBadTextBrush,
            BisectTestingFill = BisectTestingFillBrush,
            BisectTestingText = BisectTestingTextBrush,
            BisectSkippedFill = BisectSkippedFillBrush,
            BisectSkippedText = BisectSkippedTextBrush,
        };
    }
}
