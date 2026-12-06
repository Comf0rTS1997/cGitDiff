using System.Windows.Input;
using cGitDiff.Palette;

namespace cGitDiff.Tests.App;

public sealed class PaletteCommandRegistryTests
{
    private readonly CountingCommand command = new();

    [Fact]
    public void Commands_FromEverySourceAreCollected()
    {
        var registry = new PaletteCommandRegistry([new Source(Make("a.one"), Make("a.two")), new Source(Make("b.one"))]);

        Assert.Equal(["a.one", "a.two", "b.one"], registry.Commands.Select(c => c.Id));
    }

    [Fact]
    public void TwoCommandsWithOneId_AreRefused()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new PaletteCommandRegistry([new Source(Make("dup"), Make("dup"))]));

        Assert.Contains("dup", error.Message);
    }

    [Fact]
    public void TwoCommandsWithOneGesture_AreRefused_NamingBoth()
    {
        var ctrlP = new KeyGesture(Key.P, ModifierKeys.Control);

        var error = Assert.Throws<InvalidOperationException>(() => new PaletteCommandRegistry(
            [new Source(Make("palette.files") with { Gesture = ctrlP }), new Source(Make("history.pick") with { Gesture = new KeyGesture(Key.P, ModifierKeys.Control) })]));

        Assert.Contains("palette.files", error.Message);
        Assert.Contains("history.pick", error.Message);
    }

    [Fact]
    public void Listing_HidesUnavailableCommands_AndKeepsOnlyBisectSafeOnesWhileBisecting()
    {
        var registry = new PaletteCommandRegistry(
        [
            new Source(
                Make("safe") with { IsAvailable = () => true },
                Make("unsafe", false),
                Make("gone") with { IsAvailable = () => false }),
        ]);

        Assert.Equal(["safe", "unsafe"], registry.GetListed(false).Select(c => c.Id));
        Assert.Equal(["safe"], registry.GetListed(true).Select(c => c.Id));
    }

    private PaletteCommand Make(string id)
    {
        return Make(id, true);
    }

    private PaletteCommand Make(string id, bool bisectSafe)
    {
        return new PaletteCommand(id, id, "Test", command, bisectSafe);
    }

    private sealed class Source : IPaletteCommandSource
    {
        private readonly PaletteCommand[] commands;

        public Source(params PaletteCommand[] commands)
        {
            this.commands = commands;
        }

        public IReadOnlyList<PaletteCommand> GetCommands() => commands;
    }
}