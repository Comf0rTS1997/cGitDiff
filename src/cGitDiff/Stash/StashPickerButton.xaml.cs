using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace cGitDiff.Stash;

/// <summary>Status bar button that opens the stash picker and whose icon is the bin the toss lands in; the host sets its DataContext to a StashPickerViewModel.</summary>
public partial class StashPickerButton : UserControl, IStashTossBin
{
    private const string LidOpenKey = "StashLidOpenStoryboard";
    private const string LidCloseKey = "StashLidCloseStoryboard";
    private const string LidCloseShakeKey = "StashLidCloseShakeStoryboard";
    private const string ShakeKey = "StashShakeStoryboard";
    private const string MouthKey = "StashBinMouthBounds";

    public StashPickerButton()
    {
        InitializeComponent();
        Unloaded += OnUnloaded;
    }

    public Rect MouthIn(Visual space)
    {
        if (BodyPath.ActualWidth <= 0 || BodyPath.FindCommonVisualAncestor(space) is null)
        {
            return Rect.Empty;
        }

        var mouth = (Rect)FindResource(MouthKey);
        return BodyPath.TransformToVisual(space).TransformBounds(mouth);
    }

    public void OpenLid()
    {
        Begin(LidOpenKey);
    }

    public void CloseLid(bool shake)
    {
        Begin(shake ? LidCloseShakeKey : LidCloseKey);
    }

    public void Shake()
    {
        Begin(ShakeKey);
    }

    private void Begin(string storyboardKey)
    {
        var storyboard = (Storyboard)FindResource(storyboardKey);
        storyboard.Begin(this, HandoffBehavior.SnapshotAndReplace, false);
    }

    // A lid held open by a finished animation would stay open for good if the window closed mid-flight.
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        LidRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        ShakeRotation.BeginAnimation(RotateTransform.AngleProperty, null);
    }
}
