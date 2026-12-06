using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace cGitDiff.Stash;

/// <summary>The crumpled paper ball; it is placed by transforms and opacity only, and its shadow stays below it while the paper turns.</summary>
public partial class StashTossBall : UserControl
{
    private readonly RotateTransform turn = new();
    private readonly ScaleTransform scale = new();
    private readonly TranslateTransform shift = new();

    public StashTossBall()
    {
        InitializeComponent();
        Paper.RenderTransform = turn;
        scale.CenterX = Width * StashTossMotion.Half;
        scale.CenterY = Height * StashTossMotion.Half;
        var group = new TransformGroup();
        group.Children.Add(scale);
        group.Children.Add(shift);
        RenderTransform = group;
    }

    /// <summary>Puts the ball's centre at a point of its parent.</summary>
    internal void Place(Point center, double size, double stretchY, double angle)
    {
        turn.Angle = angle;
        scale.ScaleX = size / Math.Sqrt(stretchY);
        scale.ScaleY = size * Math.Sqrt(stretchY);
        shift.X = center.X - (Width * StashTossMotion.Half);
        shift.Y = center.Y - (Height * StashTossMotion.Half);
    }
}
