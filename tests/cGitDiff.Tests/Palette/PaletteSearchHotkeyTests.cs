using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using cGitDiff.Palette;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;

namespace cGitDiff.Tests.Palette;

public sealed class PaletteGestureTextParseTests
{
    [Theory]
    [InlineData(Key.Space, ModifierKeys.Control)]
    [InlineData(Key.K, ModifierKeys.Control | ModifierKeys.Shift)]
    [InlineData(Key.OemPlus, ModifierKeys.Control)]
    [InlineData(Key.OemComma, ModifierKeys.Control)]
    [InlineData(Key.OemTilde, ModifierKeys.Alt)]
    [InlineData(Key.D1, ModifierKeys.Control)]
    [InlineData(Key.F6, ModifierKeys.None)]
    [InlineData(Key.Escape, ModifierKeys.None)]
    [InlineData(Key.PageUp, ModifierKeys.Control)]
    [InlineData(Key.J, ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift | ModifierKeys.Windows)]
    public void AShownCombination_ReadsBackAsTheSameKeys(Key key, ModifierKeys modifiers)
    {
        var text = PaletteGestureText.Format(key, modifiers);

        Assert.True(PaletteGestureText.TryParse(text, out var readKey, out var readModifiers));
        Assert.Equal((key, modifiers), (readKey, readModifiers));
        Assert.Equal(text, PaletteGestureText.Format(readKey, readModifiers));
    }

    [Theory]
    [InlineData("ctrl+space", Key.Space, ModifierKeys.Control)]
    [InlineData("  Control + Shift + k ", Key.K, ModifierKeys.Control | ModifierKeys.Shift)]
    [InlineData("Ctrl+Return", Key.Enter, ModifierKeys.Control)]
    [InlineData("Alt+OemComma", Key.OemComma, ModifierKeys.Alt)]
    [InlineData("1", Key.D1, ModifierKeys.None)]
    [InlineData("+", Key.OemPlus, ModifierKeys.None)]
    public void HandWrittenText_IsReadInAnyCase_AndByTheKeysEnumNameToo(string text, Key key, ModifierKeys modifiers)
    {
        Assert.True(PaletteGestureText.TryParse(text, out var readKey, out var readModifiers));
        Assert.Equal((key, modifiers), (readKey, readModifiers));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Banana")]
    [InlineData("Hyper+K")]
    [InlineData("Ctrl Space")]
    public void TextThatNamesNoKey_IsNotRead(string text)
    {
        Assert.False(PaletteGestureText.TryParse(text, out _, out _));
    }
}

public sealed class PaletteSearchHotkeyRulesTests
{
    [Theory]
    [InlineData(Key.Space, ModifierKeys.Control)]
    [InlineData(Key.K, ModifierKeys.Control)]
    [InlineData(Key.K, ModifierKeys.Alt)]
    [InlineData(Key.Space, ModifierKeys.Control | ModifierKeys.Shift)]
    [InlineData(Key.J, ModifierKeys.Control | ModifierKeys.Windows)]
    [InlineData(Key.F6, ModifierKeys.None)]
    [InlineData(Key.F9, ModifierKeys.Shift)]
    [InlineData(Key.F2, ModifierKeys.Windows)]
    public void ACombinationWithCtrlOrAlt_OrAnFKey_CanOpenSearch(Key key, ModifierKeys modifiers)
    {
        Assert.Null(PaletteSearchHotkeyRules.Problem(key, modifiers));
    }

    [Theory]
    [InlineData(Key.LeftCtrl, ModifierKeys.Control, "Hold Ctrl or Alt and press a key")]
    [InlineData(Key.RightShift, ModifierKeys.Shift, "Hold Ctrl or Alt and press a key")]
    [InlineData(Key.LWin, ModifierKeys.Windows, "Hold Ctrl or Alt and press a key")]
    [InlineData(Key.Escape, ModifierKeys.None, "Esc keeps its usual job")]
    [InlineData(Key.Tab, ModifierKeys.Control, "Tab keeps its usual job")]
    [InlineData(Key.Enter, ModifierKeys.Alt, "Enter keeps its usual job")]
    [InlineData(Key.K, ModifierKeys.None, "K needs Ctrl or Alt, or use an F-key")]
    [InlineData(Key.D5, ModifierKeys.Shift, "Shift+5 needs Ctrl or Alt, or use an F-key")]
    [InlineData(Key.Space, ModifierKeys.None, "Space needs Ctrl or Alt, or use an F-key")]
    [InlineData(Key.K, ModifierKeys.Windows, "Win+K needs Ctrl or Alt, or use an F-key")]
    [InlineData(Key.C, ModifierKeys.Control, "Ctrl+C is kept for text editing and Windows")]
    [InlineData(Key.Left, ModifierKeys.Control | ModifierKeys.Shift, "Ctrl+Shift+Left is kept for text editing and Windows")]
    [InlineData(Key.Space, ModifierKeys.Alt, "Alt+Space is kept for text editing and Windows")]
    [InlineData(Key.F4, ModifierKeys.Alt, "Alt+F4 is kept for text editing and Windows")]
    [InlineData(Key.P, ModifierKeys.Control, "Ctrl+P is already the shortcut of another command")]
    [InlineData(Key.P, ModifierKeys.Control | ModifierKeys.Shift, "Ctrl+Shift+P is already the shortcut of another command")]
    [InlineData(Key.F5, ModifierKeys.None, "F5 is already the shortcut of another command")]
    [InlineData(Key.F7, ModifierKeys.Shift, "Shift+F7 is already the shortcut of another command")]
    [InlineData(Key.Left, ModifierKeys.Alt, "Alt+Left is already the shortcut of another command")]
    public void ACombinationThatCannotOpenSearch_SaysWhy(Key key, ModifierKeys modifiers, string expected)
    {
        Assert.Equal(expected, PaletteSearchHotkeyRules.Problem(key, modifiers));
    }

    [Fact]
    public void EveryDeclaredShortcut_IsRefused_ButTheDefaultIsNotOneOfThem()
    {
        Assert.False(PaletteShortcuts.IsDeclared(PaletteSearchHotkeyRules.DefaultKey, PaletteSearchHotkeyRules.DefaultModifiers));
        Assert.All(Enum.GetValues<PaletteShortcut>().Select(PaletteShortcuts.Text), text =>
        {
            Assert.True(PaletteGestureText.TryParse(text, out var key, out var modifiers));
            Assert.NotNull(PaletteSearchHotkeyRules.Problem(key, modifiers));
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("Ctrl+P")]
    [InlineData("K")]
    [InlineData("Esc")]
    [InlineData("Ctrl")]
    public void AMissingUnreadableOrRefusedStoredShortcut_FallsBackToCtrlSpace(string? stored)
    {
        var gesture = PaletteSearchHotkeyRules.Resolve(stored);

        Assert.Equal((Key.Space, ModifierKeys.Control), (gesture.Key, gesture.Modifiers));
        Assert.Equal("Ctrl+Space", PaletteSearchHotkeyRules.DefaultText);
    }

    [Fact]
    public void AStoredShortcutThatCanOpenSearch_IsUsed()
    {
        var gesture = PaletteSearchHotkeyRules.Resolve("alt+k");

        Assert.Equal((Key.K, ModifierKeys.Alt), (gesture.Key, gesture.Modifiers));
    }
}

/// <summary>The search shortcut of one window: heard ahead of every control, swallowed while search is open, left to dialogs, and live after a change.</summary>
[Collection(WpfCollection.Name)]
public sealed class PaletteSearchHotkeyTests
{
    private readonly WpfAppFixture wpf;

    public PaletteSearchHotkeyTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task CtrlSpace_OpensGoTo_FromATextBox_AndFromAListRow_WhichNeverSeesTheKey() => wpf.RunAsync(() =>
    {
        using var world = new HotkeyWorld();

        Assert.True(world.Keyboard.Press(world.Box, Key.Space, ModifierKeys.Control));
        Assert.Equal([PaletteMode.GoTo], world.Opened);
        Assert.True(world.Palette.IsOpen);

        world.Palette.CloseCommand.Execute(null);
        Assert.True(world.Keyboard.Press(world.Row, Key.Space, ModifierKeys.Control));

        Assert.Equal([PaletteMode.GoTo, PaletteMode.GoTo], world.Opened);
        Assert.Equal(-1, world.List.SelectedIndex);
    });

    [Fact]
    public Task OtherKeys_PassThroughToTheControls() => wpf.RunAsync(() =>
    {
        using var world = new HotkeyWorld();

        world.Keyboard.Press(world.Box, Key.Space, ModifierKeys.None);
        world.Keyboard.Press(world.Box, Key.Space, ModifierKeys.Control | ModifierKeys.Shift);
        world.Keyboard.Press(world.Box, Key.K, ModifierKeys.Control);

        Assert.Empty(world.Opened);
    });

    [Fact]
    public Task WhileSearchIsOpen_TheShortcutIsSwallowed_AndKeepsTheQuery() => wpf.RunAsync(() =>
    {
        using var world = new HotkeyWorld();
        world.Keyboard.Press(world.Box, Key.Space, ModifierKeys.Control);
        world.Palette.Query = "abc";

        Assert.True(world.Keyboard.Press(world.Pane, Key.Space, ModifierKeys.Control));

        Assert.Single(world.Opened);
        Assert.Equal("abc", world.Palette.Query);
    });

    [Fact]
    public Task InADialog_TheKeysStayTheDialogs() => wpf.RunAsync(() =>
    {
        using var world = new HotkeyWorld();

        Assert.False(world.Keyboard.Press(world.DialogPane, Key.Space, ModifierKeys.Control));

        Assert.Empty(world.Opened);
        Assert.True(PaletteSearchHotkey.IsInDialog(world.DialogPane));
        Assert.False(PaletteSearchHotkey.IsInDialog(world.Box));
    });

    [Fact]
    public Task ASavedShortcut_IsAnsweredAtOnce_AndTheOldOneNoLongerFires() => wpf.RunAsync(() =>
    {
        using var world = new HotkeyWorld();

        world.Store.Update<PaletteSettings>(current => current with { SearchHotkey = "Ctrl+K" });

        Assert.Equal((Key.K, ModifierKeys.Control), (world.Hotkey.Gesture.Key, world.Hotkey.Gesture.Modifiers));
        Assert.False(world.Keyboard.Press(world.Pane, Key.Space, ModifierKeys.Control));
        Assert.Empty(world.Opened);
        Assert.True(world.Keyboard.Press(world.Pane, Key.K, ModifierKeys.Control));
        Assert.Equal([PaletteMode.GoTo], world.Opened);
    });

    [Fact]
    public Task AChangeOnAnotherThread_IsAppliedOnTheThreadOfTheWindow() => wpf.RunAsync(async () =>
    {
        using var world = new HotkeyWorld();

        await Task.Run(() => world.Store.Update<PaletteSettings>(current => current with { SearchHotkey = "Alt+K" }));
        await Dispatcher.Yield(DispatcherPriority.Background);

        Assert.Equal((Key.K, ModifierKeys.Alt), (world.Hotkey.Gesture.Key, world.Hotkey.Gesture.Modifiers));
    });

    [Fact]
    public Task AStoredShortcutThatCannotOpenSearch_LeavesCtrlSpaceWorking() => wpf.RunAsync(() =>
    {
        using var world = new HotkeyWorld();

        world.Store.Update<PaletteSettings>(current => current with { SearchHotkey = "Ctrl+P" });

        Assert.True(world.Keyboard.Press(world.Box, Key.Space, ModifierKeys.Control));
        Assert.Equal([PaletteMode.GoTo], world.Opened);
    });

    [Fact]
    public Task AfterDetach_TheShortcutIsInert_AndAChangeIsNotHeard() => wpf.RunAsync(() =>
    {
        using var world = new HotkeyWorld();
        world.Hotkey.Detach();

        world.Store.Update<PaletteSettings>(current => current with { SearchHotkey = "Ctrl+K" });

        Assert.False(world.Keyboard.Press(world.Pane, Key.Space, ModifierKeys.Control));
        Assert.Empty(world.Opened);
        Assert.Equal((Key.Space, ModifierKeys.Control), (world.Hotkey.Gesture.Key, world.Hotkey.Gesture.Modifiers));
    });

    /// <summary>A window stand-in with a text box, a list and a dialog, and the hotkey listening on it.</summary>
    private sealed class HotkeyWorld : IDisposable
    {
        private readonly ShellTestHost host = new();

        public HotkeyWorld()
        {
            var registry = new PaletteCommandRegistry([new FakePaletteSource(new PaletteCommand("a.one", "Open repository", "Repository", new CountingCommand(), true))]);
            Palette = new PaletteViewModel(host.Launcher, registry, host.Gate, host.Workspace, new PaletteGoToIndex(host.Workspace, host.GitClient, null!), new FakeLogService(), new FakeNavigator(), host.Settings.Store);
            host.Launcher.OpenRequested += (_, mode) => Opened.Add(mode);
            List = new ListBox { ItemsSource = new[] { "a.txt", "b.txt" } };
            var root = new StackPanel();
            root.Children.Add(Box);
            root.Children.Add(List);
            root.Children.Add(Pane);
            root.Children.Add(new Wpf.Ui.Controls.ContentDialog { Content = DialogPane });
            root.Measure(new Size(400, 400));
            root.Arrange(new Rect(0, 0, 400, 400));
            root.UpdateLayout();
            Row = (ListBoxItem)List.ItemContainerGenerator.ContainerFromIndex(0);
            Hotkey = new PaletteSearchHotkey(host.Settings.Store, host.Launcher, Palette);
            Hotkey.Attach(root);
        }

        public PaletteTestKeyboard Keyboard { get; } = new();

        public List<PaletteMode> Opened { get; } = [];

        public PaletteViewModel Palette { get; }

        public PaletteSearchHotkey Hotkey { get; }

        public TextBox Box { get; } = new();

        public ListBox List { get; }

        public ListBoxItem Row { get; }

        /// <summary>Takes no keys itself, so a key handled there was handled by the hotkey.</summary>
        public Border Pane { get; } = new();

        public Border DialogPane { get; } = new();

        public cGitDiff.Settings.ISettingsStore Store => host.Settings.Store;

        public void Dispose()
        {
            Hotkey.Detach();
            Palette.Dispose();
            host.Dispose();
        }
    }
}
