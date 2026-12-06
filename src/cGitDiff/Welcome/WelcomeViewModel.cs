using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.Welcome;

/// <summary>A repository on the recent list with the name and age the welcome page shows, and its worktree count once git has answered.</summary>
public sealed partial class WelcomeRecentItem : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWorktrees))]
    [NotifyPropertyChangedFor(nameof(WorktreesText))]
    private int? worktreeCount;

    public WelcomeRecentItem(string name, string path, string age)
    {
        Name = name;
        Path = path;
        Age = age;
    }

    public string Name { get; }

    public string Path { get; }

    public string Age { get; }

    public bool HasWorktrees => WorktreeCount is not null;

    public string WorktreesText => WorktreeCount is { } count ? $"{count} worktree{(count == 1 ? string.Empty : "s")}" : string.Empty;
}

/// <summary>The page shown without a repository: the ways to get one, and the repositories opened before.</summary>
public sealed partial class WelcomeViewModel : WorkspacePageViewModel
{
    private readonly ShellRepositoryCommands repository;
    private readonly IWindowingService windows;
    private readonly IWorkspace workspace;
    private readonly WelcomeWorktreeCounter worktrees;

    public WelcomeViewModel(ISettingsStore settings, ShellRepositoryCommands repository, IWindowingService windows, IWorkspace workspace, TimeProvider time, WelcomeWorktreeCounter worktrees)
    {
        this.repository = repository;
        this.windows = windows;
        this.workspace = workspace;
        this.worktrees = worktrees;
        var now = time.GetUtcNow();
        Recent = settings.Get<ShellSettings>().RecentRepositories
            .Select(recent => new WelcomeRecentItem(Path.GetFileName(Path.TrimEndingDirectorySeparator(recent.Path)), recent.Path, ShellFormat.Age(recent.LastOpened, now)))
            .ToList();
        _ = ShowWorktreeCountsAsync();
    }

    public IReadOnlyList<WelcomeRecentItem> Recent { get; }

    public bool HasRecent => Recent.Count > 0;

    // Each repository answers on its own, so one slow or missing folder never holds back the others or the page.
    private Task ShowWorktreeCountsAsync()
    {
        return Task.WhenAll(Recent.Select(async item => item.WorktreeCount = await worktrees.CountAsync(item.Path)));
    }

    [RelayCommand]
    private Task OpenRepositoryAsync()
    {
        return repository.PickAndOpenAsync();
    }

    [RelayCommand]
    private Task CloneAsync()
    {
        return repository.CloneAsync();
    }

    [RelayCommand]
    private Task InitAsync()
    {
        return repository.InitAsync();
    }

    [RelayCommand]
    private async Task OpenRecentAsync(WelcomeRecentItem? item)
    {
        if (item is not null)
        {
            await windows.FocusWorktreeAsync(workspace, item.Path);
        }
    }
}
