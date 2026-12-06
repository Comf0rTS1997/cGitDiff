using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Branch;
using cGitDiff.History;
using cGitDiff.Operations;
using cGitDiff.Stash;
using cGitDiff.Worktree;
using cGitDiff.Workspace;

namespace cGitDiff.Shell;

/// <summary>The status bar: pickers, upstream and the running operation on the left, or a mode strip in their place; HEAD, stashes and the git log on the right.</summary>
public sealed partial class ShellStatusBarViewModel : ObservableObject, IDisposable
{
    private const string NoUpstreamText = "no upstream";
    private const string NoCommitsText = "No commits yet";
    private const string GoneSuffix = " (gone)";
    private const string MetaSeparator = " · ";
    private const string MetaLead = "· ";

    private readonly IReadOnlyList<IShellStatusModeStrip> strips;
    private readonly IWorkspace workspace;
    private readonly IShellRepoMonitor monitor;
    private readonly IWorkspaceNavigator navigator;
    private readonly TimeProvider time;

    public ShellStatusBarViewModel(
        BranchPickerViewModel branchPicker,
        WorktreePickerViewModel worktreePicker,
        StashPickerViewModel stashPicker,
        IOperationRunner runner,
        ShellGitLogViewModel gitLog,
        IAppModeGate gate,
        IWorkspace workspace,
        IEnumerable<IShellStatusModeStrip> strips,
        IShellRepoMonitor monitor,
        IWorkspaceNavigator navigator,
        TimeProvider time)
    {
        BranchPicker = branchPicker;
        WorktreePicker = worktreePicker;
        StashPicker = stashPicker;
        Runner = runner;
        GitLog = gitLog;
        Gate = gate;
        this.workspace = workspace;
        this.monitor = monitor;
        this.navigator = navigator;
        this.time = time;
        this.strips = strips.ToList();
        foreach (var strip in this.strips)
        {
            strip.PropertyChanged += OnStripChanged;
        }

        workspace.FocusChanged += OnFocusChanged;
        monitor.Changed += OnMonitorChanged;
    }

    public BranchPickerViewModel BranchPicker { get; }

    public WorktreePickerViewModel WorktreePicker { get; }

    public StashPickerViewModel StashPicker { get; }

    public IOperationRunner Runner { get; }

    public ShellGitLogViewModel GitLog { get; }

    public IAppModeGate Gate { get; }

    public bool HasRepository => workspace.Repo is not null;

    /// <summary>The view model of the first active mode strip, which replaces the whole left side; null when none is active.</summary>
    public object? ModeStripContent => strips.FirstOrDefault(strip => strip.IsActive)?.Content;

    public bool HasModeStrip => strips.Any(strip => strip.IsActive);

    public bool HasUpstream => monitor.Current.HasUpstream;

    public bool ShowNoUpstream => monitor.Current.Branch is not null && !monitor.Current.HasUpstream;

    public string UpstreamText => monitor.Current.Upstream is { } upstream ? (monitor.Current.UpstreamGone ? $"{upstream}{GoneSuffix}" : upstream) : NoUpstreamText;

    /// <summary>Ahead and behind mean nothing when the upstream branch is gone.</summary>
    public bool HasAheadBehind => monitor.Current.HasUpstream && !monitor.Current.UpstreamGone;

    public string AheadBehindText => $"↑{monitor.Current.Ahead} ↓{monitor.Current.Behind}";

    public bool HasHead => monitor.Current.Head is not null;

    public bool ShowNoCommits => monitor.Current.HasRepo && monitor.Current.Head is null;

    public string NoCommitsMessage => NoCommitsText;

    public string HeadShortId => monitor.Current.Head is { } head ? ShellFormat.ShortId(head.Id) : string.Empty;

    public string HeadSubject => monitor.Current.Head?.Subject ?? string.Empty;

    public string HeadMeta => monitor.Current.Head is { } head ? MetaLead + string.Join(MetaSeparator, head.AuthorName, ShellFormat.Age(head.AuthorTime, time.GetUtcNow())) : string.Empty;

    public string HeadToolTip => monitor.Current.Head is { } head
        ? $"HEAD {ShellFormat.ShortId(head.Id)}: {head.Subject}{Environment.NewLine}{head.AuthorName}{MetaSeparator}{ShellFormat.Age(head.AuthorTime, time.GetUtcNow())}{Environment.NewLine}Click to show it in History."
        : string.Empty;

    public void Dispose()
    {
        foreach (var strip in strips)
        {
            strip.PropertyChanged -= OnStripChanged;
        }

        workspace.FocusChanged -= OnFocusChanged;
        monitor.Changed -= OnMonitorChanged;
    }

    [RelayCommand(CanExecute = nameof(HasHead))]
    private Task OpenHeadAsync()
    {
        var head = monitor.Current.Head;
        return head is null ? Task.CompletedTask : navigator.NavigateAsync(WorkspacePageKeys.History, new HistoryPageRequest(head.Id, null));
    }

    private void OnStripChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(ModeStripContent));
        OnPropertyChanged(nameof(HasModeStrip));
    }

    private void OnFocusChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(HasRepository));
    }

    private void OnMonitorChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(HasUpstream));
        OnPropertyChanged(nameof(ShowNoUpstream));
        OnPropertyChanged(nameof(UpstreamText));
        OnPropertyChanged(nameof(AheadBehindText));
        OnPropertyChanged(nameof(HasAheadBehind));
        OnPropertyChanged(nameof(HasHead));
        OnPropertyChanged(nameof(ShowNoCommits));
        OnPropertyChanged(nameof(HeadShortId));
        OnPropertyChanged(nameof(HeadSubject));
        OnPropertyChanged(nameof(HeadMeta));
        OnPropertyChanged(nameof(HeadToolTip));
        OpenHeadCommand.NotifyCanExecuteChanged();
    }
}
