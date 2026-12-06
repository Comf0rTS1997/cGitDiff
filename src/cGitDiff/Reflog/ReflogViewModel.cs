using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using Wpf.Ui.Controls;

namespace cGitDiff.Reflog;

/// <summary>The reflog window: the entries of HEAD or of one branch in time order, paged in as the list is scrolled.</summary>
public sealed partial class ReflogViewModel : ObservableObject, IDisposable
{
    public const string HeadRef = "HEAD";
    public const int DefaultPageSize = 200;

    private readonly IHistoryLogService log;
    private readonly IRepoRefService refs;
    private readonly ReflogActions actions;
    private readonly TimeProvider time;
    private readonly IAppModeGate gate;
    private RepoContext? repo;
    private CancellationTokenSource? load;
    private Task loadTask = Task.CompletedTask;

    [ObservableProperty]
    private string selectedRef = HeadRef;

    [ObservableProperty]
    private string title = "Reflog";

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private bool hasMore;

    [ObservableProperty]
    private string errorText = string.Empty;

    public ReflogViewModel(IHistoryLogService log, IRepoRefService refs, ReflogActions actions, TimeProvider time, IAppModeGate gate)
    {
        this.log = log;
        this.refs = refs;
        this.actions = actions;
        this.time = time;
        this.gate = gate;
        gate.ModeChanged += OnModeChanged;
    }

    public ObservableCollection<ReflogRowViewModel> Rows { get; } = [];

    public ObservableCollection<string> Refs { get; } = [HeadRef];

    /// <summary>How many entries one read fetches; a test makes it small to see the paging.</summary>
    internal int PageSize { get; set; } = DefaultPageSize;

    /// <summary>The read that is still running, so a test can wait for it.</summary>
    internal Task PendingLoad => loadTask;

    public async Task ShowAsync(RepoContext repository)
    {
        repo = repository;
        Title = $"Reflog — {repository.DisplayName}";
        var known = await refs.GetRefsAsync(repository, CancellationToken.None);

        foreach (var branch in known.Branches.Select(branch => branch.Name).Where(name => !Refs.Contains(name)))
        {
            Refs.Add(branch);
        }

        await ReloadAsync();
    }

    /// <summary>The menu of one row.</summary>
    public IReadOnlyList<MenuItemModel> BuildRowMenu(ReflogRowViewModel row)
    {
        return
        [
            Gated(new MenuItemModel { Header = "Check out (detached)", Icon = SymbolRegular.ArrowDownload24, Command = CheckoutCommand, CommandParameter = row }),
            Gated(new MenuItemModel { Header = "Create branch here…", Icon = SymbolRegular.Branch24, Command = CreateBranchCommand, CommandParameter = row }),
            Gated(MenuItemModel.Submenu("Reset current branch to here", ResetItems(row)) with { Icon = SymbolRegular.ArrowReset24 }),
        ];
    }

    public void Dispose()
    {
        gate.ModeChanged -= OnModeChanged;
    }

    [RelayCommand]
    private Task LoadMoreAsync()
    {
        if (HasMore && !IsLoading)
        {
            loadTask = AppendPageAsync(load?.Token ?? CancellationToken.None);
        }

        return loadTask;
    }

    [RelayCommand(CanExecute = nameof(CanChangeRepository))]
    private Task CheckoutAsync(ReflogRowViewModel? row)
    {
        return repo is null || row is null || !gate.IsNormal ? Task.CompletedTask : actions.CheckoutAsync(repo, row.NewId);
    }

    [RelayCommand(CanExecute = nameof(CanChangeRepository))]
    private Task CreateBranchAsync(ReflogRowViewModel? row)
    {
        return repo is null || row is null || !gate.IsNormal ? Task.CompletedTask : actions.CreateBranchAsync(repo, row.NewId);
    }

    [RelayCommand(CanExecute = nameof(CanChangeRepository))]
    private Task ResetAsync(ReflogResetRequest? request)
    {
        return repo is null || request is null || !gate.IsNormal ? Task.CompletedTask : actions.ResetAsync(repo, request.Row.NewId, request.Mode);
    }

    partial void OnSelectedRefChanged(string value)
    {
        loadTask = ReloadAsync();
    }

    private static string FullRefName(string name)
    {
        return name == HeadRef ? HeadRef : RepoRefNames.LocalBranchPrefix + name;
    }

    /// <summary>Reading the reflog stays possible while bisecting; only what moves HEAD or a branch is off, and the commands refuse by themselves because code does not check CanExecute.</summary>
    private bool CanChangeRepository()
    {
        return gate.IsNormal;
    }

    private MenuItemModel Gated(MenuItemModel item)
    {
        return item with { IsEnabled = gate.IsNormal, DisabledReason = gate.DisabledReason };
    }

    private void OnModeChanged(object? sender, EventArgs e)
    {
        CheckoutCommand.NotifyCanExecuteChanged();
        CreateBranchCommand.NotifyCanExecuteChanged();
        ResetCommand.NotifyCanExecuteChanged();
    }

    private List<MenuItemModel> ResetItems(ReflogRowViewModel row)
    {
        return
        [
            ResetItem("Soft — keep changes staged", row, MergeResetMode.Soft),
            ResetItem("Mixed — keep changes unstaged", row, MergeResetMode.Mixed),
            ResetItem("Hard — discard changes…", row, MergeResetMode.Hard) with { IsDanger = true, Icon = SymbolRegular.Warning24 },
        ];
    }

    private MenuItemModel ResetItem(string header, ReflogRowViewModel row, MergeResetMode mode)
    {
        return Gated(new MenuItemModel { Header = header, Command = ResetCommand, CommandParameter = new ReflogResetRequest(row, mode) });
    }

    private Task ReloadAsync()
    {
        load?.Cancel();
        load?.Dispose();
        load = new CancellationTokenSource();
        Rows.Clear();
        HasMore = false;
        loadTask = AppendPageAsync(load.Token);
        return loadTask;
    }

    private async Task AppendPageAsync(CancellationToken cancellationToken)
    {
        if (repo is null)
        {
            return;
        }

        IsLoading = true;
        ErrorText = string.Empty;
        try
        {
            var page = await log.GetReflogAsync(repo, FullRefName(SelectedRef), Rows.Count, PageSize, cancellationToken);
            var now = time.GetUtcNow();

            foreach (var entry in page)
            {
                Rows.Add(new ReflogRowViewModel(entry, now));
            }

            HasMore = page.Count == PageSize;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (GitError error)
        {
            ErrorText = error.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }
}

/// <summary>The command parameter of a reset item: which row, and how far to reset.</summary>
public sealed record ReflogResetRequest(ReflogRowViewModel Row, MergeResetMode Mode);
