using System.Windows;
using System.Windows.Input;
using cGitDiff.Palette;

namespace cGitDiff.Settings;

/// <summary>A key combination pressed in a shortcut recorder.</summary>
public sealed record SettingsKeyPress(Key Key, ModifierKeys Modifiers);

/// <summary>Turns a box into a shortcut recorder: every key pressed in it goes to the command instead of the app, except Tab, which still moves the focus.</summary>
public static class SettingsKeyRecorder
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(SettingsKeyRecorder), new PropertyMetadata(null, OnCommandChanged));

    public static ICommand? GetCommand(DependencyObject element)
    {
        return (ICommand?)element.GetValue(CommandProperty);
    }

    public static void SetCommand(DependencyObject element, ICommand? value)
    {
        element.SetValue(CommandProperty, value);
    }

    private static void OnCommandChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not UIElement box)
        {
            return;
        }

        box.PreviewKeyDown -= OnPreviewKeyDown;
        if (e.NewValue is not null)
        {
            box.PreviewKeyDown += OnPreviewKeyDown;
        }
    }

    private static void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = PaletteSearchHotkeyRules.PressedKey(e);
        if (key == Key.Tab || GetCommand((DependencyObject)sender) is not { } command)
        {
            return;
        }

        // Taken here, so Enter and Esc neither save nor close the dialog and no shortcut of the app fires.
        e.Handled = true;
        var press = new SettingsKeyPress(key, e.KeyboardDevice.Modifiers);
        if (command.CanExecute(press))
        {
            command.Execute(press);
        }
    }
}
