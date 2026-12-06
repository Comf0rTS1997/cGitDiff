using cGitDiff.Bisect;
using cGitDiff.Palette;
using static cGitDiff.Tests.Bisect.BisectTestStates;

namespace cGitDiff.Tests.Bisect;

public sealed class BisectPaletteSourceTests : IDisposable
{
    private readonly BisectControllerHost host = new();
    private readonly BisectPaletteSource source;

    public BisectPaletteSourceTests()
    {
        source = new BisectPaletteSource(host.Controller);
    }

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public void Every_bisect_operation_is_in_the_palette_and_only_start_is_blocked_while_bisecting()
    {
        IReadOnlyList<PaletteCommand> commands = source.GetCommands();

        Assert.Equal(
            ["bisect.start", "bisect.good", "bisect.bad", "bisect.skip", "bisect.end"],
            commands.Select(command => command.Id));
        Assert.Equal([false, true, true, true, true], commands.Select(command => command.IsBisectSafe));
        Assert.All(commands, command => Assert.Equal("Bisect", command.Category));
    }

    [Fact]
    public void The_commands_bring_no_shortcut_of_their_own()
    {
        Assert.All(source.GetCommands(), command => Assert.Null(command.Gesture));
    }

    [Fact]
    public async Task Outside_a_bisect_only_start_is_available()
    {
        Assert.Equal(["bisect.start"], Available());

        await host.StartedAsync(Testing());

        Assert.Equal(["bisect.good", "bisect.bad", "bisect.skip", "bisect.end"], Available());
    }

    [Fact]
    public async Task After_the_first_bad_commit_is_found_the_verdicts_are_gone_but_ending_stays()
    {
        await host.StartedAsync(Found());

        Assert.Equal(["bisect.end"], Available());
    }

    [Fact]
    public async Task The_commands_run_the_controller_actions()
    {
        await host.StartedAsync(Testing());
        host.Service.Next = Testing();
        IReadOnlyList<PaletteCommand> commands = source.GetCommands();

        commands.Single(command => command.Id == "bisect.good").Command.Execute(null);
        commands.Single(command => command.Id == "bisect.bad").Command.Execute(null);
        commands.Single(command => command.Id == "bisect.skip").Command.Execute(null);
        commands.Single(command => command.Id == "bisect.end").Command.Execute(null);

        Assert.Equal(["mark Good -", "mark Bad -", "mark Skip -", "end"], host.Service.Calls);
    }

    private string[] Available()
    {
        return source.GetCommands().Where(command => command.CheckAvailable()).Select(command => command.Id).ToArray();
    }
}
