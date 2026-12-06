using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Toasts;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Workspace;

/// <summary>One per shell window; creates the view model of each visited page and saves the history per worktree.</summary>
public sealed partial class WorkspaceNavigator : ObservableObject, IWorkspaceNavigator, IDisposable
{
    private const string UnknownPageFormat = "The page {0} is not available.";
    private const string CreateFailedFormat = "The page {0} could not be created: {1}";
    private const string ActivateFailedFormat = "The page {0} could not be loaded: {1}";

    private readonly IServiceProvider services;
    private readonly IWorkspace workspace;
    private readonly IWorkspaceViewState viewState;
    private readonly IToastService toasts;
    private readonly Dictionary<string, WorkspacePageRegistration> pages;
    private readonly List<NavigationEntry> back = [];
    private readonly List<NavigationEntry> forward = [];
    private readonly Dictionary<string, string> selections = new(StringComparer.Ordinal);
    private NavigationEntry? current;
    private string? trackedKey;
    private bool disposed;
    private CancellationTokenSource? activation;
    private Func<WorkspacePageKey, object?, Task>? route;

    [ObservableProperty]
    private IWorkspacePageViewModel? currentPage;

    public WorkspaceNavigator(
        IServiceProvider services,
        IEnumerable<WorkspacePageRegistration> registrations,
        IWorkspace workspace,
        IWorkspaceViewState viewState,
        IToastService toasts)
    {
        this.services = services;
        this.workspace = workspace;
        this.viewState = viewState;
        this.toasts = toasts;
        pages = IndexRegistrations(registrations);
        workspace.FocusChanged += OnFocusChanged;
    }

    public WorkspacePageKey? CurrentKey => current?.Key;

    public bool CanGoBack => back.Count > 0;

    public bool CanGoForward => forward.Count > 0;

    /// <summary>Sends every navigation to another window instead of showing pages here; a secondary window has no page host of its own.</summary>
    public void RouteTo(Func<WorkspacePageKey, object?, Task> target)
    {
        route = target;
    }

    public Task NavigateAsync(WorkspacePageKey key, object? parameter)
    {
        if (route is not null)
        {
            return route(key, parameter);
        }

        CaptureSelection();
        var leaving = current;

        // A tab or a palette command opens the page on what was selected there last, in this worktree.
        parameter ??= RememberedSelection(key);
        if (leaving is not null && leaving.Key == key && Equals(leaving.Parameter, parameter))
        {
            return Task.CompletedTask;
        }

        return ShowAsync(new NavigationEntry(key, parameter), () =>
        {
            if (leaving is not null)
            {
                back.Add(leaving);
            }

            forward.Clear();
        });
    }

    public Task GoBackAsync()
    {
        CaptureSelection();
        var leaving = current;
        if (back.Count == 0 || leaving is null)
        {
            return Task.CompletedTask;
        }

        var target = back[^1];
        return ShowAsync(target, () =>
        {
            forward.Add(leaving);
            back.RemoveAt(back.Count - 1);
        });
    }

    public Task GoForwardAsync()
    {
        CaptureSelection();
        var leaving = current;
        if (forward.Count == 0 || leaving is null)
        {
            return Task.CompletedTask;
        }

        var target = forward[^1];
        return ShowAsync(target, () =>
        {
            back.Add(leaving);
            forward.RemoveAt(forward.Count - 1);
        });
    }

    public Task RestoreAsync()
    {
        var worktreeKey = workspace.WorktreeKey;
        if (worktreeKey is null)
        {
            return ShowAsync(new NavigationEntry(WorkspacePageKeys.Welcome, null), () => ReplaceHistory(new WorkspaceNavigationState()));
        }

        var saved = viewState.Get<WorkspaceNavigationState>(worktreeKey);
        var key = ResolveKey(saved.CurrentPage) ?? WorkspacePageKeys.Changes;
        return ShowAsync(new NavigationEntry(key, ParameterOf(key, saved.CurrentParameter)), () => ReplaceHistory(saved));
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        workspace.FocusChanged -= OnFocusChanged;
        SaveOutgoing();
        activation?.Cancel();
        activation?.Dispose();
        ReleasePage(CurrentPage);
    }

    private static Dictionary<string, WorkspacePageRegistration> IndexRegistrations(IEnumerable<WorkspacePageRegistration> registrations)
    {
        var index = new Dictionary<string, WorkspacePageRegistration>(StringComparer.Ordinal);
        foreach (var registration in registrations)
        {
            if (!index.TryAdd(registration.Key.Id, registration))
            {
                throw new InvalidOperationException($"The page key {registration.Key.Id} is registered twice.");
            }
        }

        return index;
    }

    private static void ReleasePage(IWorkspacePageViewModel? page)
    {
        page?.Deactivate();
        (page as IDisposable)?.Dispose();
    }

    private void OnFocusChanged(object? sender, EventArgs e)
    {
        if (route is null)
        {
            // The window already shows the new worktree, so what the page of the old one had selected is saved under the old key now.
            SaveOutgoing();
            _ = RestoreAsync();
        }
    }

    private async Task ShowAsync(NavigationEntry entry, Action updateHistory)
    {
        if (!TryCreatePage(entry.Key, out var page))
        {
            return;
        }

        updateHistory();
        activation?.Cancel();
        activation?.Dispose();
        var source = new CancellationTokenSource();
        activation = source;
        var previous = CurrentPage;
        current = entry;
        CurrentPage = page;
        ReleasePage(previous);
        OnPropertyChanged(nameof(CurrentKey));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        trackedKey = workspace.WorktreeKey;
        Persist();
        await ActivatePageAsync(entry, page, source.Token);
    }

    private bool TryCreatePage(WorkspacePageKey key, out IWorkspacePageViewModel page)
    {
        page = null!;
        if (!pages.TryGetValue(key.Id, out var registration))
        {
            toasts.Error(string.Format(UnknownPageFormat, key.Id));
            return false;
        }

        try
        {
            page = (IWorkspacePageViewModel)ActivatorUtilities.CreateInstance(services, registration.ViewModelType);
            return true;
        }
        catch (InvalidOperationException exception)
        {
            toasts.Error(string.Format(CreateFailedFormat, key.Id, exception.Message));
            return false;
        }
    }

    private async Task ActivatePageAsync(NavigationEntry entry, IWorkspacePageViewModel page, CancellationToken cancellationToken)
    {
        try
        {
            await page.ActivateAsync(entry.Parameter, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            // The page host is the boundary: a page that fails to load tells the user instead of ending the app.
            toasts.Error(string.Format(ActivateFailedFormat, entry.Key.Id, exception.Message));
        }
    }

    private WorkspacePageKey? ResolveKey(string? pageId)
    {
        return pageId is not null && pages.TryGetValue(pageId, out var registration) ? registration.Key : null;
    }

    private void ReplaceHistory(WorkspaceNavigationState saved)
    {
        selections.Clear();
        foreach (var (page, text) in saved.Selections)
        {
            selections[page] = text;
        }

        back.Clear();
        back.AddRange(ToEntries(saved.Back));
        forward.Clear();
        forward.AddRange(ToEntries(saved.Forward));
    }

    private IEnumerable<NavigationEntry> ToEntries(IReadOnlyList<WorkspaceNavigationEntry> saved)
    {
        foreach (var entry in saved)
        {
            var key = ResolveKey(entry.Page);
            if (key is { } resolved)
            {
                yield return new NavigationEntry(resolved, ParameterOf(resolved, entry.Parameter));
            }
        }
    }

    private void Persist()
    {
        PersistUnder(workspace.WorktreeKey);
    }

    private void PersistUnder(string? worktreeKey)
    {
        if (worktreeKey is null || current is null)
        {
            return;
        }

        var state = new WorkspaceNavigationState
        {
            CurrentPage = current.Key.Id,
            CurrentParameter = WorkspacePageRequestText.ToText(current.Parameter),
            Back = back.Select(ToSaved).ToList(),
            Forward = forward.Select(ToSaved).ToList(),
            Selections = new Dictionary<string, string>(selections),
        };
        viewState.Update<WorkspaceNavigationState>(worktreeKey, _ => state);
    }

    private void SaveOutgoing()
    {
        if (route is not null)
        {
            return;
        }

        CaptureSelection();
        PersistUnder(trackedKey);
    }

    // The shown page says what is selected on it, which becomes the parameter of its entry and the worktree's memory of that page.
    private void CaptureSelection()
    {
        if (current is null || CurrentPage is null || WorkspacePageSelection.Read(CurrentPage) is not { } request)
        {
            return;
        }

        current = current with { Parameter = request };
        if (WorkspacePageRequestText.ToText(request) is { } text)
        {
            selections[current.Key.Id] = text;
        }
    }

    private object? RememberedSelection(WorkspacePageKey key)
    {
        return selections.TryGetValue(key.Id, out var text) ? ParameterOf(key, text) : null;
    }

    private static WorkspaceNavigationEntry ToSaved(NavigationEntry entry)
    {
        return new WorkspaceNavigationEntry(entry.Key.Id, WorkspacePageRequestText.ToText(entry.Parameter));
    }

    private object? ParameterOf(WorkspacePageKey key, string? text)
    {
        if (text is null)
        {
            return null;
        }

        if (pages.TryGetValue(key.Id, out WorkspacePageRegistration? registration) && registration.ParseParameter is { } parse)
        {
            return parse(text);
        }

        return WorkspacePageRequestText.Parse(key.Id, text) ?? text;
    }

    private sealed record NavigationEntry(WorkspacePageKey Key, object? Parameter);
}
