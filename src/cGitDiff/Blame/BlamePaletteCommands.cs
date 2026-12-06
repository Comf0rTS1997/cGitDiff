using CommunityToolkit.Mvvm.Input;
using cGitDiff.Palette;
using cGitDiff.Toasts;
using Wpf.Ui.Controls;

namespace cGitDiff.Blame;

/// <summary>The palette commands of blame and file history; Ctrl+Shift+B is declared here once and bound by the shell.</summary>
public sealed class BlamePaletteCommands : IPaletteCommandSource
{
    public const string BlameId = "blame.file";
    public const string FileHistoryId = "blame.fileHistory";
    public const string FindId = "blame.find";

    private const string Category = "File";
    private const string NoFileText = "Pick a file first, for example in the Changes list or a commit's files.";

    private readonly BlameLauncher launcher;
    private readonly BlameFocusedFile focused;
    private readonly IToastService toasts;

    public BlamePaletteCommands(BlameLauncher launcher, BlameFocusedFile focused, IToastService toasts)
    {
        this.launcher = launcher;
        this.focused = focused;
        this.toasts = toasts;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            new PaletteCommand(BlameId, "Blame the focused file", Category, new AsyncRelayCommand(BlameAsync), false)
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.BlameFile),
                Icon = SymbolRegular.TextAlignLeft24,
                IsAvailable = HasFile,
            },
            new PaletteCommand(FileHistoryId, "Show the history of the focused file", Category, new AsyncRelayCommand(FileHistoryAsync), false)
            {
                Icon = SymbolRegular.History24,
                IsAvailable = HasFile,
            },
            // Ctrl+F is handled by the page itself, so the palette entry declares no gesture and cannot clash with the other text surfaces.
            new PaletteCommand(FindId, "Find in the blame text", Category, new RelayCommand(Find), false)
            {
                Icon = SymbolRegular.Search24,
                IsAvailable = () => focused.CurrentBlamePage is not null,
            },
        ];
    }

    private bool HasFile()
    {
        return focused.Resolve() is not null;
    }

    private Task BlameAsync()
    {
        return focused.Resolve() is { } file ? launcher.OpenBlameAsync(file.Path, file.Revision, null) : Report();
    }

    private Task FileHistoryAsync()
    {
        return focused.Resolve() is { } file ? launcher.OpenFileHistoryAsync(file.Path, file.Revision) : Report();
    }

    private void Find()
    {
        focused.CurrentBlamePage?.RequestFind();
    }

    private Task Report()
    {
        toasts.Info(NoFileText);
        return Task.CompletedTask;
    }
}
