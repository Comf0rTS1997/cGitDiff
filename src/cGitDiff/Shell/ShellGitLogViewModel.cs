using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Palette;
using cGitDiff.Platform;
using cGitDiff.Safety;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Shell;

/// <summary>The bottom drawer that lists every git command the app ran, with a box to run one more.</summary>
public sealed partial class ShellGitLogViewModel : ObservableObject, IDisposable
{
    private const string NoRepositoryText = "Open a repository first.";
    private const string RunFailedFormat = "git {0} failed: {1}";
    private const string IdlePrompt = "git>";
    private const string RunCommandText = "Run command";
    private const string CancelText = "Cancel";

    private static readonly string GitLogToolTip = PaletteShortcuts.ToolTip("Git log", PaletteShortcut.GitLog);

    private readonly GitCommandLog log;
    private readonly IPlatformUiDispatcher dispatcher;
    private readonly IGitClientFactory clients;
    private readonly IWorkspace workspace;
    private readonly IPlatformClipboardService clipboard;
    private readonly IToastService toasts;
    private readonly ISafetyGuard safety;
    private readonly IShellRepoMonitor monitor;
    private readonly IAppModeGate gate;
    private readonly CancellationTokenSource shutdown = new();

    [ObservableProperty]
    private bool isOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFailures))]
    [NotifyPropertyChangedFor(nameof(FailedToolTip))]
    [NotifyPropertyChangedFor(nameof(ToolTipText))]
    private int failedCount;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private string commandText = string.Empty;

    public ShellGitLogViewModel(
        GitCommandLog log,
        IPlatformUiDispatcher dispatcher,
        IGitClientFactory clients,
        IWorkspace workspace,
        IPlatformClipboardService clipboard,
        IToastService toasts,
        ISafetyGuard safety,
        IShellRepoMonitor monitor,
        IAppModeGate gate)
    {
        this.log = log;
        this.dispatcher = dispatcher;
        this.clients = clients;
        this.workspace = workspace;
        this.clipboard = clipboard;
        this.toasts = toasts;
        this.safety = safety;
        this.monitor = monitor;
        this.gate = gate;
        failedCount = log.FailedCount;
        Rows = new ObservableCollection<ShellGitLogRow>(log.Entries.Select(entry => new ShellGitLogRow(entry)));
        log.EntryAdded += OnEntryAdded;
        workspace.FocusChanged += OnFocusChanged;
    }

    /// <summary>The rows the drawer shows, oldest first; a virtualized list binds to it.</summary>
    public ObservableCollection<ShellGitLogRow> Rows { get; }

    public bool HasFailures => FailedCount > 0;

    public string FailedToolTip => FailedCount == 1 ? "1 failed command" : $"{FailedCount} failed commands";

    public string ToolTipText => HasFailures ? $"{GitLogToolTip}: {FailedToolTip}" : GitLogToolTip;

    /// <summary>The folder the next typed command runs in, shown as the prompt.</summary>
    public string Prompt => workspace.Repo is { } repo ? $"{repo.WorktreeRoot}>" : IdlePrompt;

    public void Dispose()
    {
        log.EntryAdded -= OnEntryAdded;
        workspace.FocusChanged -= OnFocusChanged;
        shutdown.Cancel();
        shutdown.Dispose();
    }

    [RelayCommand]
    private void Toggle()
    {
        IsOpen = !IsOpen;
    }

    [RelayCommand]
    private void Clear()
    {
        log.Clear();
        Rows.Clear();
        FailedCount = 0;
    }

    [RelayCommand]
    private void CopyLine(ShellGitLogRow? row)
    {
        if (row is not null)
        {
            clipboard.SetText(row.CommandLine);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        var repo = workspace.Repo;
        if (repo is null)
        {
            toasts.Info(NoRepositoryText);
            return;
        }

        var args = ShellGitCommandLine.Parse(CommandText);
        if (args.Count == 0)
        {
            return;
        }

        if (!await ConfirmAsync(args) || shutdown.IsCancellationRequested)
        {
            return;
        }

        // Typed commands count as writes so they queue behind the app's own writes.
        var request = GitRequest.Write(repo.WorktreeRoot, [.. args]);
        try
        {
            await clients.For(repo).RunAsync(request, shutdown.Token);
            CommandText = string.Empty;
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
        {
            // The window closed while the command ran, so there is nobody left to tell.
            return;
        }
        catch (GitError error)
        {
            toasts.Error(string.Format(RunFailedFormat, args[0], error.Message));
        }

        workspace.RequestRefresh(RepoChangeFlags.All);
    }

    // The box obeys design section 7 like the buttons do: refused, gated in bisect, protected branches and destructive commands ask first.
    private async Task<bool> ConfirmAsync(IReadOnlyList<string> args)
    {
        var risk = ShellGitCommandGuard.Assess(args);
        if (risk.Rejection is { } refusal)
        {
            toasts.Error(refusal);
            return false;
        }

        if (risk.Mutates && !gate.IsNormal)
        {
            toasts.Info(gate.DisabledReason ?? string.Empty);
            return false;
        }

        foreach (var branch in ProtectedBranchesOf(risk))
        {
            if (!await safety.ConfirmProtectedBranchAsync(branch, risk.ProtectedAction!))
            {
                return false;
            }
        }

        return risk.Destructive is not { } action || await safety.ConfirmDestructiveAsync(action, DescribeDanger(action, string.Join(' ', args)));
    }

    private IEnumerable<string> ProtectedBranchesOf(ShellGitRisk risk)
    {
        if (risk.ProtectedAction is null)
        {
            return [];
        }

        if (risk.PushTargets.Count > 0)
        {
            return risk.PushTargets;
        }

        return monitor.Current.Branch is { } current ? [current] : [];
    }

    private static DangerDialogRequest DescribeDanger(SafetyAction action, string commandLine)
    {
        var (title, consequence) = action switch
        {
            SafetyAction.HardReset => ("Hard reset?", "A hard reset throws away every uncommitted change in tracked files and moves the branch. This cannot be undone."),
            SafetyAction.Clean => ("Delete untracked files?", "Untracked files are deleted for good. Run the same command with -n first to see which ones."),
            SafetyAction.ForcePush => ("Force push?", "The branch on the server is replaced by yours. Git still refuses when someone pushed commits you have not fetched."),
            SafetyAction.DeleteBranch => ("Delete a branch?", "Commits that exist only on that branch can be lost, and a branch on the server disappears for everyone."),
            SafetyAction.DropStash => ("Drop a stash?", "The changes saved in the stash are removed for good."),
            _ => ("Discard changes?", "Changes in your files are overwritten. This cannot be undone."),
        };
        return new DangerDialogRequest(title, consequence, RunCommandText, CancelText) { Items = [$"git {commandLine}"] };
    }

    partial void OnIsOpenChanged(bool value)
    {
        if (!value)
        {
            return;
        }

        log.AcknowledgeFailures();
        FailedCount = 0;
    }

    private bool CanRun() => CommandText.Trim().Length > 0;

    private void OnEntryAdded(object? sender, GitCommandLogEntry entry)
    {
        dispatcher.Post(() => AddRow(entry));
    }

    private void AddRow(GitCommandLogEntry entry)
    {
        Rows.Add(new ShellGitLogRow(entry));
        if (Rows.Count > GitCommandLog.DefaultCapacity)
        {
            Rows.RemoveAt(0);
        }

        if (IsOpen)
        {
            log.AcknowledgeFailures();
        }

        FailedCount = log.FailedCount;
    }

    private void OnFocusChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(Prompt));
    }
}
