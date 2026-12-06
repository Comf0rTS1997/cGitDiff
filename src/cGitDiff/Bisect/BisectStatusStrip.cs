using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Core.Bisect;
using cGitDiff.Platform;
using cGitDiff.Shell;

namespace cGitDiff.Bisect;

/// <summary>The strip that takes over the left of the status bar while bisecting.</summary>
public sealed class BisectStatusStrip : ObservableObject, IShellStatusModeStrip, IDisposable
{
    private readonly BisectSession session;
    private readonly BisectController controller;
    private readonly IPlatformUiDispatcher dispatcher;
    private BisectStripViewModel? content;

    public BisectStatusStrip(BisectSession session, BisectController controller, IPlatformUiDispatcher dispatcher)
    {
        this.session = session;
        this.controller = controller;
        this.dispatcher = dispatcher;
        session.Changed += OnSessionChanged;
        Rebuild();
    }

    public bool IsActive => content is not null;

    public object? Content => content;

    public void Dispose()
    {
        session.Changed -= OnSessionChanged;
    }

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        dispatcher.Post(Rebuild);
    }

    private void Rebuild()
    {
        content = session.State is { } state ? new BisectStripViewModel(state, controller.ShowCommitAsync) : null;
        OnPropertyChanged(nameof(IsActive));
        OnPropertyChanged(nameof(Content));
    }
}
