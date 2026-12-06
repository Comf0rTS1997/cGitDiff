using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;
using cGitDiff.Palette;

namespace cGitDiff.Submodule;

/// <summary>The submodule commands of the palette; they are listed only while the repository has submodules and never while bisecting.</summary>
public sealed class SubmodulePaletteCommands : IPaletteCommandSource
{
    public const string UpdateId = "submodule.update";
    public const string OpenId = "submodule.open";

    private const string Category = "Submodule";

    private readonly SubmoduleActions actions;

    public SubmodulePaletteCommands(SubmoduleActions actions)
    {
        this.actions = actions;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            Command(UpdateId, "Initialize and update all submodules", SymbolRegular.ArrowSync24, new AsyncRelayCommand(() => actions.UpdateAsync(null, true))),
            Command(OpenId, "Open submodule…", SymbolRegular.FolderOpen24, new AsyncRelayCommand(actions.OpenPromptedAsync)),
        ];
    }

    private PaletteCommand Command(string id, string title, SymbolRegular icon, ICommand command)
    {
        return new PaletteCommand(id, title, Category, command, false)
        {
            Icon = icon,
            IsAvailable = () => actions.HasSubmodules,
        };
    }
}
