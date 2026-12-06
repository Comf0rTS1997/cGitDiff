using CommunityToolkit.Mvvm.Input;
using cGitDiff.Dialogs;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Tests.App;
using Microsoft.Extensions.DependencyInjection;
using cGitDiff.Tests.Shell;

namespace cGitDiff.Tests.Palette;

/// <summary>The palette picks a target and then offers the actions of its menu, so refs, stashes, worktrees, remotes, files and operations in progress are all reachable.</summary>
public sealed class PaletteOperationCommandsTests : IDisposable
{
    private readonly FakeDialogService dialogs = new();
    private readonly AppTestComposition app = new();

    public void Dispose()
    {
        app.Dispose();
    }

    [Fact]
    public async Task A_short_list_is_shown_as_it_is_and_the_pick_maps_back_to_the_list_index()
    {
        var chooser = new PaletteMenuChooser(new ChoosingDialogs(2));

        int? picked = await chooser.PickAsync("Pick", ["a", "b", "c"]);

        Assert.Equal(2, picked);
    }

    [Fact]
    public async Task A_long_list_is_narrowed_by_a_name_filter_before_the_dialog_and_the_cap_holds()
    {
        string[] labels = [.. Enumerable.Range(0, 5000).Select(index => $"feature/item-{index}")];
        var asking = new ChoosingDialogs(0) { Filter = "item-49" };
        var chooser = new PaletteMenuChooser(asking);

        int? picked = await chooser.PickAsync("Pick", labels);

        Assert.True(asking.ChoicesShown <= PaletteMenuChooser.MaxChoices);
        Assert.Equal(labels.IndexOf("feature/item-49"), picked);
    }

    [Fact]
    public async Task Cancelling_the_filter_or_the_choice_gives_nothing_and_an_empty_list_says_so()
    {
        var cancelled = new ChoosingDialogs(null) { Filter = null };
        var chooser = new PaletteMenuChooser(cancelled);

        Assert.Null(await chooser.PickAsync("Pick", [.. Enumerable.Range(0, 100).Select(index => index.ToString())]));
        Assert.Null(await new PaletteMenuChooser(dialogs).PickAsync("Pick", []));
        Assert.Single(dialogs.Errors);
    }

    [Fact]
    public async Task Running_a_menu_offers_only_enabled_actions_flattens_submenus_and_runs_the_picked_one()
    {
        var ran = new List<string>();
        MenuItemModel[] menu =
        [
            new MenuItemModel { Header = "Disabled", IsEnabled = false, Command = new RelayCommand(() => ran.Add("disabled")) },
            MenuItemModel.Separator(),
            MenuItemModel.Submenu("Reset", [new MenuItemModel { Header = "Hard", Command = new RelayCommand(() => ran.Add("hard")) }]),
            new MenuItemModel
            {
                Header = "Delete",
                Command = new AsyncRelayCommand(() =>
                {
                    ran.Add("delete");
                    return Task.CompletedTask;
                }),
            },
        ];
        var asking = new ChoosingDialogs(1);

        await new PaletteMenuChooser(asking).RunAsync("Actions", menu);

        Assert.Equal(["Reset › Hard", "Delete"], asking.Labels);
        Assert.Equal(["delete"], ran);
    }

    [Fact]
    public void The_real_container_registers_every_operation_family_in_the_palette_with_unique_ids()
    {
        using var scope = app.Provider.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<PaletteCommandRegistry>();

        string[] ids = ["ref.actions", "stash.actions", "worktree.actions", "remote.actions", "changes.file-actions", "state.actions", "changes.stash-staged", "changes.stash-keep-index"];

        Assert.All(ids, id => Assert.Contains(registry.Commands, command => command.Id == id));
        Assert.All(registry.Commands.Where(command => ids.Contains(command.Id)), command => Assert.False(command.IsBisectSafe));
    }

    private sealed class ChoosingDialogs : IDialogService
    {
        private readonly int? choice;

        public ChoosingDialogs(int? choice)
        {
            this.choice = choice;
        }

        public string? Filter { get; init; } = string.Empty;

        public int ChoicesShown { get; private set; }

        public List<string> Labels { get; } = [];

        public void AttachHost(Wpf.Ui.Controls.ContentDialogHost host)
        {
        }

        public Task<bool> ConfirmAsync(ConfirmDialogRequest request) => Task.FromResult(true);

        public Task<bool> ConfirmDangerAsync(DangerDialogRequest request) => Task.FromResult(true);

        public Task ShowErrorAsync(ErrorDialogRequest request) => Task.CompletedTask;

        public Task<string?> PromptTextAsync(PromptDialogRequest request) => Task.FromResult(Filter);

        public Task<int?> ChooseAsync(ChoiceDialogRequest request)
        {
            ChoicesShown = request.Choices.Count;
            Labels.AddRange(request.Choices.Select(item => item.Label));
            return Task.FromResult(choice);
        }

        public Task<bool> ShowCustomAsync(CustomDialogRequest request) => Task.FromResult(true);
    }
}
