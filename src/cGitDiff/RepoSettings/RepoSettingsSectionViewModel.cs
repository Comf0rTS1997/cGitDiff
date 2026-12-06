using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.AppModes;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using Wpf.Ui.Controls;

namespace cGitDiff.RepoSettings;

/// <summary>One section of the repository settings window; it reloads from git each time it is shown and stops changing anything while the mode gate is closed.</summary>
public abstract partial class RepoSettingsSectionViewModel : ObservableObject, IDisposable
{
    private readonly IAppModeGate gate;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? error;

    protected RepoSettingsSectionViewModel(string title, SymbolRegular icon, IAppModeGate gate)
    {
        Title = title;
        Icon = icon;
        this.gate = gate;
        gate.ModeChanged += OnModeChanged;
    }

    public string Title { get; }

    public SymbolRegular Icon { get; }

    public bool HasError => Error is not null;

    /// <summary>False while the gate is closed, as in bisect; the section then only shows.</summary>
    public bool IsWritable => gate.IsNormal;

    /// <summary>Why the section cannot change anything, or null while it can.</summary>
    public string? DisabledReason => gate.DisabledReason;

    /// <summary>The repository the section reads and changes; set before the first load.</summary>
    protected RepoContext? Repo { get; private set; }

    public void Dispose()
    {
        gate.ModeChanged -= OnModeChanged;
    }

    public async Task LoadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Repo = repo;
        IsLoading = true;
        Error = null;

        try
        {
            await LoadCoreAsync(repo, cancellationToken);
        }
        catch (Exception exception) when (exception is GitError or IOException)
        {
            Error = exception.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Reloads after one of the section's own actions changed something.</summary>
    protected Task ReloadAsync()
    {
        return Repo is { } repo ? LoadAsync(repo, CancellationToken.None) : Task.CompletedTask;
    }

    /// <summary>Raises CanExecuteChanged on every command that changes something.</summary>
    protected abstract void RefreshWriteCommands();

    protected abstract Task LoadCoreAsync(RepoContext repo, CancellationToken cancellationToken);

    private void OnModeChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(IsWritable));
        OnPropertyChanged(nameof(DisabledReason));
        RefreshWriteCommands();
    }
}
