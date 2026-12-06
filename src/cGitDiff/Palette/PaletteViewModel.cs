using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Settings;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Palette;

/// <summary>The palette of one window: Go to a file, commit or ref, or run any command; it filters as the user types and never blocks the UI.</summary>
public sealed partial class PaletteViewModel : ObservableObject, IDisposable
{
    public const string CommandPrefix = ">";

    private const int MaxResults = 60;
    private const int EmptyQueryBranchCount = 12;
    private const int CommitSearchDelayMilliseconds = 250;
    private const int MinCommitQueryLength = 3;
    private const int MinShaQueryLength = 4;
    private const int CommitResultCount = 25;
    private const string GoToPlaceholder = "Go to branch, worktree, file or commit — type > for commands";
    private const string CommandPlaceholder = "Type a command";
    private const string ReadFailedFormat = "The repository could not be read: {0}";

    private readonly IPaletteLauncher launcher;
    private readonly PaletteCommandRegistry registry;
    private readonly IAppModeGate gate;
    private readonly IWorkspace workspace;
    private readonly PaletteGoToIndex index;
    private readonly IHistoryLogService log;
    private readonly IWorkspaceNavigator navigator;
    private readonly ISettingsStore settings;
    private CancellationTokenSource? refresh;

    [ObservableProperty]
    private bool isOpen;

    [ObservableProperty]
    private string query = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<PaletteItem> items = [];

    [ObservableProperty]
    private int selectedIndex;

    [ObservableProperty]
    private string? statusText;

    public PaletteViewModel(
        IPaletteLauncher launcher,
        PaletteCommandRegistry registry,
        IAppModeGate gate,
        IWorkspace workspace,
        PaletteGoToIndex index,
        IHistoryLogService log,
        IWorkspaceNavigator navigator,
        ISettingsStore settings)
    {
        this.launcher = launcher;
        this.registry = registry;
        this.gate = gate;
        this.workspace = workspace;
        this.index = index;
        this.log = log;
        this.navigator = navigator;
        this.settings = settings;
        launcher.OpenRequested += OnOpenRequested;
    }

    public bool IsCommandMode => Query.StartsWith(CommandPrefix, StringComparison.Ordinal);

    public string Placeholder => IsCommandMode ? CommandPlaceholder : GoToPlaceholder;

    public bool HasItems => Items.Count > 0;

    public bool ShowNoMatches => IsOpen && Items.Count == 0 && StatusText is null && Query.Trim().Length > 0;

    public void Dispose()
    {
        launcher.OpenRequested -= OnOpenRequested;
        refresh?.Cancel();
        refresh?.Dispose();
    }

    [RelayCommand]
    private void Close()
    {
        IsOpen = false;
        CancelRefresh();
    }

    [RelayCommand]
    private void MoveNext()
    {
        SelectedIndex = Math.Min(Items.Count - 1, SelectedIndex + 1);
    }

    [RelayCommand]
    private void MovePrevious()
    {
        SelectedIndex = Math.Max(0, SelectedIndex - 1);
    }

    [RelayCommand]
    private Task RunSelectedAsync()
    {
        return SelectedIndex >= 0 && SelectedIndex < Items.Count ? ActivateAsync(Items[SelectedIndex]) : Task.CompletedTask;
    }

    [RelayCommand]
    private async Task ActivateAsync(PaletteItem? item)
    {
        if (item is null)
        {
            return;
        }

        Close();
        if (item.CommandId is { } id)
        {
            settings.Update<PaletteSettings>(current => current.WithRecent(id));
        }

        await item.Activate();
    }

    partial void OnQueryChanged(string value)
    {
        OnPropertyChanged(nameof(IsCommandMode));
        OnPropertyChanged(nameof(Placeholder));
        if (IsOpen)
        {
            _ = RefreshAsync();
        }
    }

    partial void OnItemsChanged(IReadOnlyList<PaletteItem> value)
    {
        SelectedIndex = value.Count > 0 ? 0 : -1;
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(ShowNoMatches));
    }

    partial void OnStatusTextChanged(string? value)
    {
        OnPropertyChanged(nameof(ShowNoMatches));
    }

    private void OnOpenRequested(object? sender, PaletteMode mode)
    {
        var text = mode == PaletteMode.Commands ? CommandPrefix : string.Empty;
        IsOpen = true;
        if (Query == text)
        {
            _ = RefreshAsync();
            return;
        }

        Query = text;
    }

    private void CancelRefresh()
    {
        refresh?.Cancel();
        refresh?.Dispose();
        refresh = null;
    }

    private async Task RefreshAsync()
    {
        CancelRefresh();
        var source = new CancellationTokenSource();
        refresh = source;
        var token = source.Token;
        StatusText = null;
        try
        {
            if (IsCommandMode)
            {
                Items = BuildCommandItems(Query[CommandPrefix.Length..].Trim());
                return;
            }

            await RefreshGoToAsync(Query.Trim(), token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (GitError error)
        {
            StatusText = string.Format(ReadFailedFormat, error.Message);
        }
    }

    private async Task RefreshGoToAsync(string text, CancellationToken token)
    {
        var data = await index.LoadAsync(token);
        var bisecting = gate.Mode == AppMode.Bisect;
        var local = await Task.Run(() => BuildGoToItems(data, text, bisecting), token);
        Items = local;
        var repo = workspace.Repo;
        if (repo is null || !WantsCommitSearch(text))
        {
            return;
        }

        await Task.Delay(CommitSearchDelayMilliseconds, token);
        var commits = await FindCommitsAsync(repo, text, token);
        if (commits.Count > 0)
        {
            Items = local.Concat(commits).Take(MaxResults).ToList();
        }
    }

    private IReadOnlyList<PaletteItem> BuildGoToItems(PaletteGoToData data, string text, bool bisecting)
    {
        if (text.Length == 0)
        {
            return data.Branches.Take(EmptyQueryBranchCount).Select(name => BranchItem(PaletteItemKind.Branch, name, [])).ToList();
        }

        var matches = new List<(double Score, PaletteItem Item)>();
        AddMatches(matches, data.Branches, text, (name, marks) => BranchItem(PaletteItemKind.Branch, name, marks));
        if (!bisecting)
        {
            AddMatches(matches, data.Files, text, FileItem);
        }

        AddMatches(matches, data.RemoteBranches, text, (name, marks) => BranchItem(PaletteItemKind.Remote, name, marks));
        AddMatches(matches, data.Tags, text, TagItem);
        return matches.OrderByDescending(match => match.Score).Take(MaxResults).Select(match => match.Item).ToList();
    }

    private static void AddMatches(List<(double Score, PaletteItem Item)> target, IReadOnlyList<string> names, string text, Func<string, IReadOnlyList<int>, PaletteItem> make)
    {
        var best = new PriorityQueue<(string Name, double Score), double>();
        foreach (var name in names)
        {
            if (!PaletteFuzzyMatcher.TryMatch(text, name, out var score))
            {
                continue;
            }

            best.Enqueue((name, score), score);
            if (best.Count > MaxResults)
            {
                best.Dequeue();
            }
        }

        while (best.TryDequeue(out var entry, out _))
        {
            var marks = new List<int>();
            PaletteFuzzyMatcher.TryMatch(text, entry.Name, marks, out _);
            target.Add((entry.Score, make(entry.Name, marks)));
        }
    }

    private IReadOnlyList<PaletteItem> BuildCommandItems(string filter)
    {
        var recent = settings.Get<PaletteSettings>().RecentCommandIds;
        var scored = new List<(double Score, int Recency, PaletteCommand Command, List<int> Marks)>();
        foreach (var command in registry.GetListed(gate.Mode == AppMode.Bisect))
        {
            var marks = new List<int>();
            if (PaletteFuzzyMatcher.TryMatch(filter, command.Title, marks, out var score))
            {
                var recency = recent.ToList().IndexOf(command.Id);
                scored.Add((score, recency < 0 ? int.MaxValue : recency, command, marks));
            }
        }

        var ordered = filter.Length == 0
            ? scored.OrderBy(entry => entry.Recency).ThenBy(entry => entry.Command.Category, StringComparer.Ordinal).ThenBy(entry => entry.Command.Title, StringComparer.Ordinal)
            : scored.OrderByDescending(entry => entry.Score).ThenBy(entry => entry.Recency);
        return ordered.Take(MaxResults).Select(entry => CommandItem(entry.Command, entry.Marks)).ToList();
    }

    private PaletteItem CommandItem(PaletteCommand command, IReadOnlyList<int> marks)
    {
        var shortcut = command.Gesture is { } gesture ? PaletteGestureText.Format(gesture) : null;
        return new PaletteItem(PaletteItemKind.Command, command.Title, shortcut, command.Icon ?? SymbolRegular.ChevronRight24, marks, () => RunCommand(command))
        {
            CommandId = command.Id,
        };
    }

    private static Task RunCommand(PaletteCommand command)
    {
        if (command.Command.CanExecute(null))
        {
            command.Command.Execute(null);
        }

        return Task.CompletedTask;
    }

    private PaletteItem BranchItem(PaletteItemKind kind, string name, IReadOnlyList<int> marks)
    {
        var icon = kind == PaletteItemKind.Remote ? SymbolRegular.Cloud24 : SymbolRegular.BranchFork24;
        return new PaletteItem(kind, name, null, icon, marks, () => ShowInHistory(new HistoryPageRequest(null, name)));
    }

    private PaletteItem TagItem(string name, IReadOnlyList<int> marks)
    {
        return new PaletteItem(PaletteItemKind.Tag, name, null, SymbolRegular.Tag24, marks, () => ShowInHistory(new HistoryPageRequest(null, name)));
    }

    private PaletteItem FileItem(string path, IReadOnlyList<int> marks)
    {
        return new PaletteItem(PaletteItemKind.File, path, null, SymbolRegular.Document24, marks, () => navigator.NavigateAsync(WorkspacePageKeys.FileHistory, new HistoryFilePageRequest(path, null)));
    }

    private PaletteItem CommitItem(HistoryCommitHeader header)
    {
        var label = $"{header.Id.ToShortString(7)} {header.Subject}";
        return new PaletteItem(PaletteItemKind.Commit, label, null, SymbolRegular.Circle24, [], () => ShowInHistory(new HistoryPageRequest(header.Id, null)));
    }

    private Task ShowInHistory(HistoryPageRequest request)
    {
        return navigator.NavigateAsync(WorkspacePageKeys.History, request);
    }

    private static bool WantsCommitSearch(string text)
    {
        return IsShaPrefix(text) ? text.Length >= MinShaQueryLength : text.Length >= MinCommitQueryLength;
    }

    private static bool IsShaPrefix(string text)
    {
        return text.Length >= MinShaQueryLength && text.All(Uri.IsHexDigit);
    }

    private async Task<IReadOnlyList<PaletteItem>> FindCommitsAsync(RepoContext repo, string text, CancellationToken token)
    {
        if (IsShaPrefix(text))
        {
            var header = await log.GetHeaderAsync(repo, text, token);
            return header is null ? [] : [CommitItem(header)];
        }

        var request = new HistoryLogQuery { Scope = HistoryLogScope.AllRefs, Grep = text, MaxCount = CommitResultCount };
        await foreach (var batch in log.StreamAsync(repo, request, token))
        {
            return batch.Commits.Select(CommitItem).ToList();
        }

        return [];
    }
}
