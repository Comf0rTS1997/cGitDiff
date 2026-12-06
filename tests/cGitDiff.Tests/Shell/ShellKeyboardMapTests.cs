using System.Windows.Input;
using cGitDiff.Palette;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Shell;

/// <summary>The shortcuts of design section 8 that belong to the shell, taken from the real container.</summary>
public sealed class ShellKeyboardMapTests : IDisposable
{
    private readonly AppTestComposition app = new();

    public void Dispose()
    {
        app.Dispose();
    }

    private IReadOnlyList<(Key Key, ModifierKeys Modifiers)> Gestures()
    {
        using var scope = app.Provider.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<PaletteCommandRegistry>();
        return registry.Commands.Where(command => command.Gesture is not null).Select(command => (command.Gesture!.Key, command.Gesture.Modifiers)).ToList();
    }

    [Fact]
    public void EveryShellShortcutOfTheKeyboardMap_IsDeclaredOnce()
    {
        var gestures = Gestures();
        (Key, ModifierKeys)[] expected =
        [
            (Key.P, ModifierKeys.Control),
            (Key.P, ModifierKeys.Control | ModifierKeys.Shift),
            (Key.D1, ModifierKeys.Control),
            (Key.D2, ModifierKeys.Control),
            (Key.O, ModifierKeys.Control),
            (Key.R, ModifierKeys.Alt),
            (Key.F5, ModifierKeys.None),
            (Key.F, ModifierKeys.Control | ModifierKeys.Shift),
            (Key.L, ModifierKeys.Control | ModifierKeys.Shift),
            (Key.U, ModifierKeys.Control | ModifierKeys.Shift),
            (Key.OemTilde, ModifierKeys.Control),
            (Key.OemComma, ModifierKeys.Control),
            (Key.Left, ModifierKeys.Alt),
            (Key.Right, ModifierKeys.Alt),
        ];

        Assert.All(expected, gesture => Assert.Single(gestures, candidate => candidate == gesture));
    }

    [Fact]
    public void NoGestureIsDeclaredTwice_AcrossEverySource()
    {
        var gestures = Gestures();

        Assert.Equal(gestures.Count, gestures.Distinct().Count());
    }

    [Fact]
    public void EveryShellCommandIsReachableFromThePalette()
    {
        using var scope = app.Provider.CreateScope();
        var ids = scope.ServiceProvider.GetRequiredService<PaletteCommandRegistry>().Commands.Select(command => command.Id).ToList();

        string[] expected =
        [
            "shell.showChanges", "shell.showHistory", "shell.fetch", "shell.pull", "shell.push", "shell.forcePush", "shell.pushTags",
            "shell.refresh", "shell.gitLog", "shell.menu", "shell.settings", "shell.about", "shell.openRepository", "shell.cloneRepository",
            "shell.createRepository", "shell.closeRepository", "palette.goTo", "palette.commands",
        ];
        Assert.All(expected, id => Assert.Contains(id, ids));
    }
}

/// <summary>Asking the keyboard for its focus needs the UI thread, so these run on the shared WPF dispatcher.</summary>
[Collection(WpfCollection.Name)]
public sealed class ShellTextInputGateTests
{
    private readonly WpfAppFixture wpf;

    public ShellTextInputGateTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task ACommandMarkedForTextInput_IsStillRunnableWhenNothingIsFocused() => wpf.RunAsync(() =>
    {
        var gate = new cGitDiff.AppModes.AppModeGate();
        var command = new ShellGatedCommand(new CountingCommand(), gate, true, true);

        Assert.False(ShellTextInputFocus.IsTextInputFocused());
        Assert.True(command.CanExecute(null));
    });
}

/// <summary>Ctrl+Z is the app's Undo, so it stays on in panes where typing edits nothing.</summary>
[Collection(WpfCollection.Name)]
public sealed class ShellTextInputKindTests
{
    private readonly WpfAppFixture wpf;

    public ShellTextInputKindTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task AnEditableTextBox_AndAPasswordBox_TakeTyping() => wpf.RunAsync(() =>
    {
        Assert.True(ShellTextInputFocus.IsTextInput(new System.Windows.Controls.TextBox()));
        Assert.True(ShellTextInputFocus.IsTextInput(new System.Windows.Controls.PasswordBox()));
    });

    [Fact]
    public Task AReadOnlyTextBox_TakesNoTyping() => wpf.RunAsync(() =>
    {
        Assert.False(ShellTextInputFocus.IsTextInput(new System.Windows.Controls.TextBox { IsReadOnly = true }));
    });

    [Fact]
    public Task AnEditableEditorPane_TakesTyping_AReadOnlyOneDoesNot() => wpf.RunAsync(() =>
    {
        var editable = new ICSharpCode.AvalonEdit.TextEditor { Text = "one" };
        var readOnly = new ICSharpCode.AvalonEdit.TextEditor { Text = "one", IsReadOnly = true };

        Assert.True(ShellTextInputFocus.IsTextInput(editable.TextArea));
        Assert.False(ShellTextInputFocus.IsTextInput(readOnly.TextArea));
    });

    [Fact]
    public Task ThingsThatAreNotTextInput_AreNotTextInput() => wpf.RunAsync(() =>
    {
        Assert.False(ShellTextInputFocus.IsTextInput(null));
        Assert.False(ShellTextInputFocus.IsTextInput(new System.Windows.Controls.Button()));
    });
}
