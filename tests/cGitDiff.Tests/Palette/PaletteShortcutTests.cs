using System.Windows.Input;
using cGitDiff.Palette;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Palette;

public sealed class PaletteGestureTextTests
{
    [Theory]
    [InlineData(Key.OemComma, ModifierKeys.Control, "Ctrl+,")]
    [InlineData(Key.OemTilde, ModifierKeys.Control, "Ctrl+`")]
    [InlineData(Key.OemPeriod, ModifierKeys.Alt, "Alt+.")]
    [InlineData(Key.D1, ModifierKeys.Control, "Ctrl+1")]
    [InlineData(Key.F, ModifierKeys.Control | ModifierKeys.Shift, "Ctrl+Shift+F")]
    [InlineData(Key.Left, ModifierKeys.Alt, "Alt+Left")]
    [InlineData(Key.F5, ModifierKeys.None, "F5")]
    [InlineData(Key.F7, ModifierKeys.Shift, "Shift+F7")]
    [InlineData(Key.Escape, ModifierKeys.None, "Esc")]
    [InlineData(Key.Enter, ModifierKeys.Control, "Ctrl+Enter")]
    [InlineData(Key.Space, ModifierKeys.None, "Space")]
    public void AKeyCombination_ReadsAsTheKeysYouPress(Key key, ModifierKeys modifiers, string expected)
    {
        Assert.Equal(expected, PaletteGestureText.Format(key, modifiers));
    }

    [Fact]
    public void AGesture_ReadsTheSameAsItsKeys()
    {
        Assert.Equal("Ctrl+,", PaletteGestureText.Format(new KeyGesture(Key.OemComma, ModifierKeys.Control)));
    }
}

public sealed class PaletteShortcutsTests
{
    [Fact]
    public void ATooltip_NamesTheShortcutTheWindowBinds()
    {
        Assert.Equal("Back (Alt+Left)", PaletteShortcuts.ToolTip("Back", PaletteShortcut.Back));
        Assert.Equal("Git log (Ctrl+`)", PaletteShortcuts.ToolTip("Git log", PaletteShortcut.GitLog));
    }

    [Fact]
    public void EveryShortcut_HasKeysThatFormat()
    {
        Assert.All(Enum.GetValues<PaletteShortcut>(), shortcut => Assert.False(string.IsNullOrWhiteSpace(PaletteShortcuts.Text(shortcut))));
    }

    [Fact]
    public void ACommandWhoseGestureDiffersFromTheShownOne_IsRefusedByTheRegistry()
    {
        var wrong = new PaletteCommand("shell.settings", "Settings", "App", new CountingCommand(), true) { Gesture = new KeyGesture(Key.S, ModifierKeys.Control) };

        var error = Assert.Throws<InvalidOperationException>(() => new PaletteCommandRegistry([new FakePaletteSource(wrong)]));

        Assert.Contains("shell.settings: Ctrl+S / Ctrl+,", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryGestureOfTheRealApp_IsOneTheLabelsShow()
    {
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<PaletteCommandRegistry>();
        var shown = Enum.GetValues<PaletteShortcut>().Select(PaletteShortcuts.Text).ToHashSet(StringComparer.Ordinal);

        var gestures = registry.Commands.Where(command => command.Gesture is not null).ToList();

        Assert.NotEmpty(gestures);
        Assert.Empty(PaletteShortcuts.Mismatches(registry.Commands));
        Assert.All(
            Enum.GetValues<PaletteShortcut>().Where(shortcut => PaletteShortcuts.CommandId(shortcut) is not null),
            shortcut => Assert.Equal(PaletteShortcuts.Text(shortcut), PaletteGestureText.Format(registry.Commands.Single(command => command.Id == PaletteShortcuts.CommandId(shortcut)).Gesture!)));
        Assert.All(gestures, command => Assert.Contains(PaletteGestureText.Format(command.Gesture!), shown));
    }
}

public sealed class PaletteShortcutRowTests : IDisposable
{
    private readonly ShellTestHost host = new();
    private readonly PaletteLauncher launcher = new();
    private readonly PaletteViewModel palette;

    public PaletteShortcutRowTests()
    {
        var settings = new PaletteCommand("shell.settings", "Settings", "App", new CountingCommand(), true) { Gesture = PaletteShortcuts.Gesture(PaletteShortcut.Settings) };
        var gitLog = new PaletteCommand("shell.gitLog", "Toggle git log", "View", new CountingCommand(), true) { Gesture = PaletteShortcuts.Gesture(PaletteShortcut.GitLog) };
        var registry = new PaletteCommandRegistry([new FakePaletteSource(settings, gitLog)]);
        var index = new PaletteGoToIndex(host.Workspace, host.GitClient, null!);
        palette = new PaletteViewModel(launcher, registry, host.Gate, host.Workspace, index, new FakeLogService(), new FakeNavigator(), host.Settings.Store);
    }

    public void Dispose()
    {
        palette.Dispose();
        host.Dispose();
    }

    [Fact]
    public void TheOemShortcuts_ShowAsKeys_NotAsEnumNames()
    {
        launcher.Open(PaletteMode.Commands);

        Assert.Equal("Ctrl+,", palette.Items.Single(item => item.Label == "Settings").Shortcut);
        Assert.Equal("Ctrl+`", palette.Items.Single(item => item.Label == "Toggle git log").Shortcut);
    }
}
