using System.Windows;
using System.Windows.Input;
using cGitDiff.AppModes;
using cGitDiff.Palette;

namespace cGitDiff.Shell;

/// <summary>Binds the gesture of every palette command to the window, which makes the palette the one place a shortcut is declared.</summary>
public static class ShellKeyBindings
{
    public static void Apply(UIElement target, IEnumerable<PaletteCommand> commands, IAppModeGate gate)
    {
        foreach (var command in commands)
        {
            if (command.Gesture is null)
            {
                continue;
            }

            var gated = new ShellGatedCommand(command.Command, gate, command.IsBisectSafe, command.IsSuppressedInTextInput);
            target.InputBindings.Add(new KeyBinding(gated, command.Gesture));
        }
    }
}
