using System.Windows;
using System.Windows.Input;
using cGitDiff.Palette;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Palette;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Shell;

/// <summary>Every open shell window opens search on Ctrl+Space, and on the shortcut saved in Settings as soon as it is saved.</summary>
[Collection(WpfCollection.Name)]
public sealed class ShellSearchHotkeyTests
{
    private readonly WpfAppFixture wpf;

    public ShellSearchHotkeyTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task CtrlSpace_OpensGoTo_InEveryWindow_AndASavedShortcutTakesOverInAllOfThemLive() => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        using var first = app.Provider.CreateScope();
        using var second = app.Provider.CreateScope();
        var keyboard = new PaletteTestKeyboard();
        var firstWindow = first.ServiceProvider.GetRequiredService<ShellWindow>();
        var secondWindow = second.ServiceProvider.GetRequiredService<ShellWindow>();
        try
        {
            var firstPalette = first.ServiceProvider.GetRequiredService<PaletteViewModel>();
            var secondPalette = second.ServiceProvider.GetRequiredService<PaletteViewModel>();
            var firstOpened = new List<PaletteMode>();
            first.ServiceProvider.GetRequiredService<IPaletteLauncher>().OpenRequested += (_, mode) => firstOpened.Add(mode);

            Assert.True(keyboard.Press(CommandBar(firstWindow), Key.Space, ModifierKeys.Control));
            Assert.Equal([PaletteMode.GoTo], firstOpened);
            Assert.True(firstPalette.IsOpen);
            Assert.False(secondPalette.IsOpen);

            app.Provider.GetRequiredService<ISettingsStore>().Update<PaletteSettings>(current => current with { SearchHotkey = "Ctrl+K" });

            Assert.False(keyboard.Press(CommandBar(secondWindow), Key.Space, ModifierKeys.Control));
            Assert.False(secondPalette.IsOpen);
            Assert.True(keyboard.Press(CommandBar(secondWindow), Key.K, ModifierKeys.Control));
            Assert.True(secondPalette.IsOpen);
            Assert.Equal((Key.K, ModifierKeys.Control), Gesture(first));
        }
        finally
        {
            firstWindow.Close();
            secondWindow.Close();
        }
    });

    [Fact]
    public Task AClosedWindow_StopsListening() => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        var window = scope.ServiceProvider.GetRequiredService<ShellWindow>();

        window.Close();
        app.Provider.GetRequiredService<ISettingsStore>().Update<PaletteSettings>(current => current with { SearchHotkey = "Ctrl+K" });

        Assert.Equal((Key.Space, ModifierKeys.Control), Gesture(scope));
        Assert.False(new PaletteTestKeyboard().Press(CommandBar(window), Key.Space, ModifierKeys.Control));
        Assert.False(scope.ServiceProvider.GetRequiredService<PaletteViewModel>().IsOpen);
    });

    private static UIElement CommandBar(ShellWindow window)
    {
        return (UIElement)window.FindName("CommandBar");
    }

    private static (Key, ModifierKeys) Gesture(IServiceScope scope)
    {
        var gesture = scope.ServiceProvider.GetRequiredService<PaletteSearchHotkey>().Gesture;
        return (gesture.Key, gesture.Modifiers);
    }
}
