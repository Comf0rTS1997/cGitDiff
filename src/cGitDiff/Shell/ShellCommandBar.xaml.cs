using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using cGitDiff.Themes;

namespace cGitDiff.Shell;

/// <summary>The view selector, the search box, the sync slot and the menu button at the right end; the host sets its DataContext to a ShellCommandBarViewModel.</summary>
public partial class ShellCommandBar : UserControl
{
    private const int SlideMilliseconds = 200;
    private const string IndicatorMarginKey = "ViewTabIndicatorMargin";
    private const double SamePlaceTolerance = 0.5;
    private const string SearchWidthKey = "ShellSearchBoxWidth";
    private const string SearchMinWidthKey = "ShellSearchBoxMinWidth";

    private INotifyPropertyChanged? observed;
    private double targetLeft;
    private double targetWidth;
    private double slideFromLeft;
    private double slideFromWidth;

    public ShellCommandBar()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        ChangesTab.SizeChanged += OnTabLayoutChanged;
        HistoryTab.SizeChanged += OnTabLayoutChanged;
        TabIndicatorLayer.SizeChanged += OnTabLayoutChanged;
        SearchSlot.SizeChanged += OnSearchLayoutChanged;
        SizeChanged += OnSearchLayoutChanged;
        Unloaded += OnUnloaded;
    }

    /// <summary>The menu button, which the main menu opens below.</summary>
    public FrameworkElement MenuAnchor => MenuButton;

    /// <summary>The search box, which the palette grows out of when it opens.</summary>
    public FrameworkElement SearchAnchor => SearchBox;

    /// <summary>With animations off the underline jumps to the new tab instead of sliding.</summary>
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == MotionScope.AnimationsOnProperty && !(bool)e.NewValue)
        {
            Place(false);
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Detach();
        if (e.NewValue is INotifyPropertyChanged model)
        {
            observed = model;
            model.PropertyChanged += OnModelChanged;
        }

        Place(false);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Detach();
    }

    private void Detach()
    {
        if (observed is not null)
        {
            observed.PropertyChanged -= OnModelChanged;
            observed = null;
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ShellCommandBarViewModel.IsChangesActive) or nameof(ShellCommandBarViewModel.IsHistoryActive))
        {
            Place(true);
        }
    }

    // A tab that grows or moves, such as the Changes tab when its count appears, takes the underline with it; one still sliding is steered to the new place.
    private void OnTabLayoutChanged(object sender, SizeChangedEventArgs e)
    {
        Place(TabIndicator.HasAnimatedProperties || TabIndicatorShift.HasAnimatedProperties);
    }

    // The box is centred on the bar, which spans the window, so it lines up with the palette whatever width the tabs and the sync buttons take.
    private void OnSearchLayoutChanged(object sender, SizeChangedEventArgs e)
    {
        var slotLeft = SearchSlot.TransformToVisual(this).Transform(new Point(0, 0)).X;
        var preferred = (double)FindResource(SearchWidthKey);
        var minimum = (double)FindResource(SearchMinWidthKey);
        var fit = ShellCommandBarSearchLayout.Fit(SearchSlot.ActualWidth, (ActualWidth / 2) - slotLeft, preferred, minimum);
        SearchBox.Width = fit.Width;
        SearchBox.Margin = new Thickness(fit.Left, 0, 0, 0);
    }

    private FrameworkElement? ActiveTab()
    {
        if (DataContext is not ShellCommandBarViewModel model)
        {
            return null;
        }

        return model.IsChangesActive ? ChangesTab : model.IsHistoryActive ? HistoryTab : null;
    }

    private void Place(bool slide)
    {
        var tab = ActiveTab();
        if (tab is null || tab.ActualWidth <= 0)
        {
            TabIndicator.Visibility = Visibility.Collapsed;
            return;
        }

        var margin = (Thickness)FindResource(IndicatorMarginKey);
        var left = tab.TransformToVisual(TabIndicatorLayer).Transform(new Point(0, 0)).X + margin.Left;
        var width = Math.Max(0, tab.ActualWidth - margin.Left - margin.Right);

        // The first time it shows, and after it was hidden, it appears where it belongs instead of sliding in from the edge.
        var wasShown = TabIndicator.Visibility == Visibility.Visible;
        TabIndicator.Visibility = Visibility.Visible;
        if (wasShown && IsAt(left, width))
        {
            return;
        }

        if (slide && MotionScope.GetAnimationsOn(this) && wasShown)
        {
            SlideTo(left, width);
            return;
        }

        StopSliding();
        Rest(left, width);
    }

    private bool IsAt(double left, double width)
    {
        return Math.Abs(targetLeft - left) < SamePlaceTolerance && Math.Abs(targetWidth - width) < SamePlaceTolerance;
    }

    private void Rest(double left, double width)
    {
        targetLeft = left;
        targetWidth = width;
        TabIndicatorShift.X = left;
        TabIndicator.Width = width;
    }

    private void SlideTo(double left, double width)
    {
        // A clock that has not ticked yet still reads as its resting value, so a slide in progress is steered from where it began.
        var sliding = TabIndicatorShift.HasAnimatedProperties;
        var fromLeft = sliding && Math.Abs(TabIndicatorShift.X - targetLeft) < SamePlaceTolerance ? slideFromLeft : TabIndicatorShift.X;
        var fromWidth = sliding && Math.Abs(TabIndicator.Width - targetWidth) < SamePlaceTolerance ? slideFromWidth : TabIndicator.Width;
        slideFromLeft = fromLeft;
        slideFromWidth = fromWidth;

        // The resting values are the new ones, so the underline stays where it belongs when the animations end.
        Rest(left, width);
        TabIndicatorShift.BeginAnimation(TranslateTransform.XProperty, Slide(fromLeft, left));
        TabIndicator.BeginAnimation(WidthProperty, Slide(fromWidth, width));
    }

    private void StopSliding()
    {
        TabIndicatorShift.BeginAnimation(TranslateTransform.XProperty, null);
        TabIndicator.BeginAnimation(WidthProperty, null);
    }

    private static DoubleAnimation Slide(double from, double to)
    {
        return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(SlideMilliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        };
    }
}
