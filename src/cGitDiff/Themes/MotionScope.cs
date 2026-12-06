using System.Windows;

namespace cGitDiff.Themes;

/// <summary>The window sets this on itself, and every element below it reads whether animations play.</summary>
public static class MotionScope
{
    public static readonly DependencyProperty AnimationsOnProperty = DependencyProperty.RegisterAttached(
        "AnimationsOn",
        typeof(bool),
        typeof(MotionScope),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetAnimationsOn(DependencyObject element)
    {
        return (bool)element.GetValue(AnimationsOnProperty);
    }

    public static void SetAnimationsOn(DependencyObject element, bool value)
    {
        element.SetValue(AnimationsOnProperty, value);
    }
}
