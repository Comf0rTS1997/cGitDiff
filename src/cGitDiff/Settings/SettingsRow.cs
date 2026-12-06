using System.Windows;
using System.Windows.Controls;

namespace cGitDiff.Settings;

/// <summary>One setting as a flat card: a title with a short explanation on the left and the control on the right.</summary>
public sealed class SettingsRow : ContentControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title),
        typeof(string),
        typeof(SettingsRow),
        new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description),
        typeof(string),
        typeof(SettingsRow),
        new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty IsDescriptionCodeProperty = DependencyProperty.Register(
        nameof(IsDescriptionCode),
        typeof(bool),
        typeof(SettingsRow),
        new PropertyMetadata(false));

    static SettingsRow()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(SettingsRow), new FrameworkPropertyMetadata(typeof(SettingsRow)));
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <summary>True when the description is a path or a command, which reads in the code font.</summary>
    public bool IsDescriptionCode
    {
        get => (bool)GetValue(IsDescriptionCodeProperty);
        set => SetValue(IsDescriptionCodeProperty, value);
    }
}
