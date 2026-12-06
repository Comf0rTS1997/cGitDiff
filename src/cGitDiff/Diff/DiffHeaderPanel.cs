using System.Windows;
using System.Windows.Controls;

namespace cGitDiff.Diff;

/// <summary>Lays the diff header out in one row and, as it narrows, gives up space in steps: the control labels turn into icons, then the controls with the lowest fold rank move into the More menu one by one, and the path trims last.</summary>
public sealed class DiffHeaderPanel : Panel
{
    private const double PathShare = 0.5;
    private const int CompactStage = 1;
    private const int SettlePassesPerStage = 2;

    /// <summary>Zero means the control never folds; otherwise the lower the rank, the sooner the control folds.</summary>
    public static readonly DependencyProperty FoldRankProperty = DependencyProperty.RegisterAttached(
        "FoldRank", typeof(int), typeof(DiffHeaderPanel), new FrameworkPropertyMetadata(0));

    public static readonly DependencyProperty FoldIdProperty = DependencyProperty.RegisterAttached(
        "FoldId", typeof(string), typeof(DiffHeaderPanel), new FrameworkPropertyMetadata(string.Empty));

    /// <summary>True while the controls show their icons only; every element under the panel can read it.</summary>
    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.RegisterAttached(
        "IsCompact", typeof(bool), typeof(DiffHeaderPanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    private readonly Dictionary<UIElement, double> fullWidths = [];
    private readonly Dictionary<UIElement, double> compactWidths = [];
    private int stage;

    /// <summary>The controls folded into the More menu right now, the first to fold first.</summary>
    public IReadOnlyList<string> FoldedIds => Folded(stage).Select(GetFoldId).ToList();

    public static int GetFoldRank(DependencyObject element)
    {
        return (int)element.GetValue(FoldRankProperty);
    }

    public static void SetFoldRank(DependencyObject element, int value)
    {
        element.SetValue(FoldRankProperty, value);
    }

    public static string GetFoldId(DependencyObject element)
    {
        return (string)element.GetValue(FoldIdProperty);
    }

    public static void SetFoldId(DependencyObject element, string value)
    {
        element.SetValue(FoldIdProperty, value);
    }

    public static bool GetIsCompact(DependencyObject element)
    {
        return (bool)element.GetValue(IsCompactProperty);
    }

    public static void SetIsCompact(DependencyObject element, bool value)
    {
        element.SetValue(IsCompactProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        UIElement? path = InternalChildren.OfType<DiffHeaderPathPanel>().FirstOrDefault();
        Show(Math.Min(stage, LastStage()), availableSize.Height);
        path?.Measure(new Size(double.PositiveInfinity, availableSize.Height));

        if (!double.IsInfinity(availableSize.Width))
        {
            Settle(availableSize, Math.Min(path?.DesiredSize.Width ?? 0, availableSize.Width * PathShare));
            path?.Measure(new Size(Math.Max(0, availableSize.Width - WidthOfActions()), availableSize.Height));
        }

        double height = InternalChildren.Cast<UIElement>().Select(child => child.DesiredSize.Height).DefaultIfEmpty(0).Max();
        return new Size(Math.Min(availableSize.Width, (path?.DesiredSize.Width ?? 0) + WidthOfActions()), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        UIElement? path = InternalChildren.OfType<DiffHeaderPathPanel>().FirstOrDefault();
        path?.Arrange(new Rect(0, 0, path.DesiredSize.Width, finalSize.Height));
        double x = Math.Max(path?.DesiredSize.Width ?? 0, finalSize.Width - WidthOfActions());

        foreach (UIElement action in Actions().Where(IsPresent))
        {
            action.Arrange(new Rect(x, 0, action.DesiredSize.Width, finalSize.Height));
            x += action.DesiredSize.Width;
        }

        return finalSize;
    }

    // Goes a step further while the controls do not fit beside the path and a step back while they would; the widths seen at each stage keep it from flipping the header to find out.
    private void Settle(Size availableSize, double pathBudget)
    {
        for (int guard = SettlePassesPerStage * (LastStage() + 1); guard > 0; guard--)
        {
            if (!Fits(stage, availableSize.Width, pathBudget) && stage < LastStage())
            {
                Show(stage + 1, availableSize.Height);
            }
            else if (stage > 0 && Fits(stage - 1, availableSize.Width, pathBudget))
            {
                Show(stage - 1, availableSize.Height);
            }
            else
            {
                return;
            }
        }
    }

    private bool Fits(int candidate, double width, double pathBudget)
    {
        List<UIElement> folded = Folded(candidate);
        Dictionary<UIElement, double> seen = candidate >= CompactStage ? compactWidths : fullWidths;
        double actions = Actions().Where(action => !folded.Contains(action)).Sum(action => seen.GetValueOrDefault(action, fullWidths.GetValueOrDefault(action, action.DesiredSize.Width)));
        return pathBudget + actions <= width;
    }

    private void Show(int next, double height)
    {
        stage = next;
        SetValue(IsCompactProperty, stage >= CompactStage);
        List<UIElement> folded = Folded(stage);

        foreach (UIElement slot in Actions().Where(action => GetFoldRank(action) > 0))
        {
            slot.Visibility = folded.Contains(slot) ? Visibility.Collapsed : Visibility.Visible;
        }

        Dictionary<UIElement, double> seen = stage >= CompactStage ? compactWidths : fullWidths;

        foreach (UIElement action in Actions())
        {
            action.Measure(new Size(double.PositiveInfinity, height));

            if (IsPresent(action))
            {
                seen[action] = action.DesiredSize.Width;
            }
        }
    }

    private double WidthOfActions()
    {
        return Actions().Where(IsPresent).Sum(action => action.DesiredSize.Width);
    }

    private IEnumerable<UIElement> Actions()
    {
        return InternalChildren.Cast<UIElement>().Where(child => child is not DiffHeaderPathPanel);
    }

    private static bool IsPresent(UIElement element)
    {
        return element.Visibility != Visibility.Collapsed;
    }

    // A control whose own content is hidden has nothing to give back, so folding it would only waste a step.
    private List<UIElement> Foldable()
    {
        return Actions().Where(action => GetFoldRank(action) > 0 && action is Decorator { Child.Visibility: not Visibility.Collapsed }).OrderBy(GetFoldRank).ToList();
    }

    // The first control folds at stage two, after the labels have turned into icons at stage one.
    private List<UIElement> Folded(int atStage)
    {
        return Foldable().Take(Math.Max(0, atStage - CompactStage)).ToList();
    }

    private int LastStage()
    {
        return CompactStage + Foldable().Count;
    }
}
