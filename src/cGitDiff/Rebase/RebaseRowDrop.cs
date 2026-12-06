using System.Windows;

namespace cGitDiff.Rebase;

/// <summary>Marks the row a drag would drop before, so its template can draw the accent line above it.</summary>
public static class RebaseRowDrop
{
    public static readonly DependencyProperty IsTargetProperty = DependencyProperty.RegisterAttached(
        "IsTarget", typeof(bool), typeof(RebaseRowDrop), new PropertyMetadata(false));

    public static bool GetIsTarget(DependencyObject element)
    {
        return (bool)element.GetValue(IsTargetProperty);
    }

    public static void SetIsTarget(DependencyObject element, bool value)
    {
        element.SetValue(IsTargetProperty, value);
    }
}
