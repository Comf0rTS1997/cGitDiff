using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using cGitDiff.Settings;
using Wpf.Ui.Controls;

namespace cGitDiff.Palette;

/// <summary>Opens search on the user's shortcut from anywhere in one window, and follows a change of it in Settings without a restart.</summary>
public sealed class PaletteSearchHotkey
{
    private readonly ISettingsStore settings;
    private readonly IPaletteLauncher launcher;
    private readonly PaletteViewModel palette;
    private UIElement? target;

    public PaletteSearchHotkey(ISettingsStore settings, IPaletteLauncher launcher, PaletteViewModel palette)
    {
        this.settings = settings;
        this.launcher = launcher;
        this.palette = palette;
        Gesture = Read();
    }

    /// <summary>The shortcut the window answers now.</summary>
    public KeyGesture Gesture { get; private set; }

    /// <summary>Listens on the window ahead of every control, since a list or an editor would otherwise take the keys first.</summary>
    public void Attach(UIElement window)
    {
        target = window;
        Gesture = Read();
        window.AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler(OnPreviewKeyDown));
        settings.Changed += OnSettingsChanged;
    }

    public void Detach()
    {
        settings.Changed -= OnSettingsChanged;
        target?.RemoveHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler(OnPreviewKeyDown));
        target = null;
    }

    /// <summary>True when the element sits in a dialog, whose keys stay its own.</summary>
    internal static bool IsInDialog(DependencyObject? element)
    {
        for (var node = element; node is not null; node = Parent(node))
        {
            if (node is ContentDialog)
            {
                return true;
            }
        }

        return false;
    }

    // Popup content has no visual parent, so the walk goes on through the logical tree.
    private static DependencyObject? Parent(DependencyObject node)
    {
        var visualParent = node is Visual ? VisualTreeHelper.GetParent(node) : null;
        return visualParent ?? LogicalTreeHelper.GetParent(node);
    }

    private KeyGesture Read()
    {
        return PaletteSearchHotkeyRules.Resolve(settings.Get<PaletteSettings>().SearchHotkey);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = PaletteSearchHotkeyRules.PressedKey(e);
        if (key != Gesture.Key || e.KeyboardDevice.Modifiers != Gesture.Modifiers)
        {
            return;
        }

        // A dialog keeps the keys, so the recorder in Settings can take this very shortcut.
        if (IsInDialog(e.OriginalSource as DependencyObject))
        {
            return;
        }

        // An open palette keeps its query, and the handled key types no space into it.
        e.Handled = true;
        if (!palette.IsOpen)
        {
            launcher.Open(PaletteMode.GoTo);
        }
    }

    // A record can change on any thread, so the shortcut is read again on the thread of the window.
    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (!e.Affects<PaletteSettings>() || target is not { } window)
        {
            return;
        }

        if (!window.Dispatcher.CheckAccess())
        {
            window.Dispatcher.BeginInvoke(Rebind);
            return;
        }

        Rebind();
    }

    private void Rebind()
    {
        Gesture = Read();
    }
}
