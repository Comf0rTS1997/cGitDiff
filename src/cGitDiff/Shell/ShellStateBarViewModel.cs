using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Platform;

namespace cGitDiff.Shell;

/// <summary>The state bars under the command bar: every entry of every contributed source, in order.</summary>
public sealed partial class ShellStateBarViewModel : ObservableObject, IDisposable
{
    private readonly IReadOnlyList<IShellStateBarSource> sources;
    private readonly IPlatformUiDispatcher dispatcher;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEntries))]
    private IReadOnlyList<ShellStateBarEntry> entries = [];

    public ShellStateBarViewModel(IEnumerable<IShellStateBarSource> sources, IPlatformUiDispatcher dispatcher)
    {
        this.sources = sources.ToList();
        this.dispatcher = dispatcher;
        foreach (var source in this.sources)
        {
            source.Changed += OnSourceChanged;
        }

        Refresh();
    }

    public bool HasEntries => Entries.Count > 0;

    public void Dispose()
    {
        foreach (var source in sources)
        {
            source.Changed -= OnSourceChanged;
        }
    }

    private void OnSourceChanged(object? sender, EventArgs e)
    {
        dispatcher.Post(Refresh);
    }

    private void Refresh()
    {
        Entries = sources.SelectMany(source => source.Entries).OrderBy(entry => entry.Order).ToList();
    }
}
