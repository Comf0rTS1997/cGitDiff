using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace cGitDiff.Tests.Palette;

/// <summary>Presses a key at an element with chosen modifiers held, routed as the window routes it, without the real keyboard.</summary>
public sealed class PaletteTestKeyboard
{
    private readonly HeldKeyboard keyboard = new();
    private readonly NoWindowSource source = new();

    /// <summary>Raises PreviewKeyDown at the element, then KeyDown when nothing took it; true when something took the key.</summary>
    public bool Press(UIElement element, Key key, ModifierKeys modifiers)
    {
        keyboard.Held = modifiers;
        var preview = new KeyEventArgs(keyboard, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        element.RaiseEvent(preview);
        if (preview.Handled)
        {
            return true;
        }

        var down = new KeyEventArgs(keyboard, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent };
        element.RaiseEvent(down);
        return down.Handled;
    }

    private sealed class HeldKeyboard : KeyboardDevice
    {
        public HeldKeyboard()
            : base(InputManager.Current)
        {
        }

        public ModifierKeys Held { get; set; }

        protected override KeyStates GetKeyStatesFromSystem(Key key)
        {
            var isDown = key switch
            {
                Key.LeftCtrl => Held.HasFlag(ModifierKeys.Control),
                Key.LeftAlt => Held.HasFlag(ModifierKeys.Alt),
                Key.LeftShift => Held.HasFlag(ModifierKeys.Shift),
                Key.LWin => Held.HasFlag(ModifierKeys.Windows),
                _ => false,
            };
            return isDown ? KeyStates.Down : KeyStates.None;
        }
    }

    // A key event names the source it came from, and these tests need none on screen.
    private sealed class NoWindowSource : PresentationSource
    {
        public override Visual? RootVisual { get; set; }

        public override bool IsDisposed => false;

        protected override CompositionTarget? GetCompositionTargetCore()
        {
            return null;
        }
    }
}
