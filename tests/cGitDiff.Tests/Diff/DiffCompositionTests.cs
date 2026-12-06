using System.Windows.Input;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Palette;
using cGitDiff.Settings;
using cGitDiff.Tests.App;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Diff;

/// <summary>The real container with the diff feature: the view model resolves with every service and the palette commands are declared once.</summary>
public sealed class DiffCompositionTests : IDisposable
{
    private readonly AppTestComposition app = new();

    public void Dispose()
    {
        app.Dispose();
    }

    [Fact]
    public void The_diff_services_resolve_from_the_core_registration()
    {
        Assert.NotNull(app.Provider.GetRequiredService<IDiffService>());
        Assert.NotNull(app.Provider.GetRequiredService<IDiffContentReader>());
        Assert.IsType<DiffService>(app.Provider.GetRequiredService<IDiffService>());
    }

    [Fact]
    public void The_view_model_resolves_in_a_window_scope_and_each_request_gets_a_new_one()
    {
        using IServiceScope scope = app.Provider.CreateScope();

        var first = scope.ServiceProvider.GetRequiredService<DiffViewModel>();
        var second = scope.ServiceProvider.GetRequiredService<DiffViewModel>();

        Assert.NotSame(first, second);
        Assert.Same(scope.ServiceProvider.GetRequiredService<DiffActiveView>(), scope.ServiceProvider.GetRequiredService<DiffActiveView>());
    }

    [Fact]
    public async Task A_resolved_view_model_loads_a_real_diff()
    {
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "one\ntwo\n", "base");
        repo.Write("a.txt", "one\nTWO\n");
        using IServiceScope scope = app.Provider.CreateScope();
        var vm = scope.ServiceProvider.GetRequiredService<DiffViewModel>();
        var location = new DiffLocation(await DiffTestKit.OpenAsync(repo), new DiffTarget.WorkingTreeVsIndex(), "a.txt", null);

        await vm.LoadAsync(location, CancellationToken.None);

        Assert.Equal(DiffViewState.Text, vm.State);
        Assert.Equal((1, 1), (vm.AddedCount, vm.RemovedCount));
    }

    [Fact]
    public void The_diff_palette_commands_have_unique_ids_and_one_gesture()
    {
        using IServiceScope scope = app.Provider.CreateScope();
        IReadOnlyList<PaletteCommand> commands = scope.ServiceProvider.GetServices<IPaletteCommandSource>().OfType<DiffPaletteCommands>().Single().GetCommands();

        Assert.Equal(commands.Count, commands.Select(c => c.Id).Distinct().Count());
        PaletteCommand toggle = Assert.Single(commands, c => c.Gesture is not null);
        Assert.Equal("diff.toggleLayout", toggle.Id);
        Assert.Equal((Key.D, ModifierKeys.Control | ModifierKeys.Shift), (toggle.Gesture!.Key, toggle.Gesture.Modifiers));
    }

    [Fact]
    public void The_toggle_command_flips_the_saved_mode_and_attached_views_follow()
    {
        using IServiceScope scope = app.Provider.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<ISettingsStore>();
        var vm = scope.ServiceProvider.GetRequiredService<DiffViewModel>();
        vm.AttachToSettings();
        PaletteCommand toggle = scope.ServiceProvider.GetServices<IPaletteCommandSource>().OfType<DiffPaletteCommands>().Single().GetCommands().Single(c => c.Id == "diff.toggleLayout");
        DiffViewMode before = vm.Mode;

        toggle.Command.Execute(null);

        Assert.NotEqual(before, vm.Mode);
        Assert.Equal(vm.Mode, settings.Get<DiffSettings>().Mode);
        vm.DetachFromSettings();
    }

    [Fact]
    public void The_navigation_commands_act_on_the_diff_touched_last_and_are_hidden_without_one()
    {
        using IServiceScope scope = app.Provider.CreateScope();
        var active = scope.ServiceProvider.GetRequiredService<DiffActiveView>();
        var vm = scope.ServiceProvider.GetRequiredService<DiffViewModel>();
        vm.Source = DiffSamples.TwoHunks();
        var seen = new List<DiffNavigationDirection>();
        vm.NavigationRequested += (_, direction) => seen.Add(direction);
        IReadOnlyList<PaletteCommand> commands = scope.ServiceProvider.GetServices<IPaletteCommandSource>().OfType<DiffPaletteCommands>().Single().GetCommands();
        PaletteCommand next = commands.Single(c => c.Id == "diff.nextChange");

        Assert.False(next.CheckAvailable());
        active.Activate(vm);
        Assert.True(next.CheckAvailable());
        next.Command.Execute(null);

        Assert.Equal([DiffNavigationDirection.Next], seen);
    }
}
