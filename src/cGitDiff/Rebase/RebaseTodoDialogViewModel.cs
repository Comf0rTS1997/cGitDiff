using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Git;
using cGitDiff.Core.Rebase;
using cGitDiff.Dialogs;

namespace cGitDiff.Rebase;

/// <summary>The interactive rebase editor: the commits to replay, an action for each, and the order they run in.</summary>
public sealed partial class RebaseTodoDialogViewModel : ObservableObject, IDialogConfirmGate
{
    private static readonly Dictionary<Key, RebaseTodoAction> ActionKeys = new()
    {
        [Key.P] = RebaseTodoAction.Pick,
        [Key.S] = RebaseTodoAction.Squash,
        [Key.F] = RebaseTodoAction.Fixup,
        [Key.R] = RebaseTodoAction.Reword,
        [Key.E] = RebaseTodoAction.Edit,
        [Key.D] = RebaseTodoAction.Drop,
    };

    private readonly IRebaseTodoService todos;
    private readonly Func<string, Task<string>> messageLoader;

    [ObservableProperty]
    private RebaseTodoRowViewModel? selectedRow;

    public RebaseTodoDialogViewModel(IReadOnlyList<RebaseTodoLine> lines, IRebaseTodoService todos, Func<string, Task<string>> messageLoader)
    {
        this.todos = todos;
        this.messageLoader = messageLoader;

        foreach (var line in lines)
        {
            var row = new RebaseTodoRowViewModel(line);
            row.PropertyChanged += (_, args) => OnRowChanged(row, args.PropertyName);
            Rows.Add(row);
        }

        Refresh();
    }

    public ObservableCollection<RebaseTodoRowViewModel> Rows { get; } = [];

    /// <summary>Why the list cannot start yet, or null.</summary>
    public string? Problem => todos.Validate(ToLines());

    public bool CanConfirm => Problem is null && Rows.Any(row => row.IsCommit && !row.IsDropped);

    public int ResultingCommitCount => Rows.Count(row => row.IsCommit && row.Action is RebaseTodoAction.Pick or RebaseTodoAction.Reword or RebaseTodoAction.Edit);

    public string FooterText => $"{ResultingCommitCount} commits after rebase · drag rows or use Alt+↑/↓ · keys P R E S F D set the action of the focused row";

    public IReadOnlyList<RebaseTodoLine> ToLines()
    {
        return Rows.Select(row => row.ToLine()).ToList();
    }

    /// <summary>Moves a row to the place of another, as a drag and drop does.</summary>
    public void MoveRow(int from, int to)
    {
        if (from < 0 || to < 0 || from >= Rows.Count || to >= Rows.Count || from == to)
        {
            return;
        }

        var moving = Rows[from];
        Rows.Move(from, to);
        SelectedRow = moving;
        Refresh();
    }

    /// <summary>Applies a P, S, F, R, E or D key to the selected row; false when the key is no action or the action is not allowed there.</summary>
    public bool TryApplyKey(Key key)
    {
        if (SelectedRow is not { IsCommit: true } row || !ActionKeys.TryGetValue(key, out var action) || !row.AvailableActions.Contains(action))
        {
            return false;
        }

        row.Action = action;
        return true;
    }

    [RelayCommand]
    private void MoveUp()
    {
        MoveSelected(-1);
    }

    [RelayCommand]
    private void MoveDown()
    {
        MoveSelected(1);
    }

    private void MoveSelected(int step)
    {
        if (SelectedRow is not null)
        {
            var index = Rows.IndexOf(SelectedRow);
            MoveRow(index, index + step);
        }
    }

    private void OnRowChanged(RebaseTodoRowViewModel row, string? property)
    {
        if (property == nameof(RebaseTodoRowViewModel.Action))
        {
            Refresh();
            _ = LoadMessageAsync(row);
        }
        else if (property == nameof(RebaseTodoRowViewModel.Message))
        {
            RaiseState();
        }
    }

    private async Task LoadMessageAsync(RebaseTodoRowViewModel row)
    {
        if (row.Action != RebaseTodoAction.Reword || row.Message is not null)
        {
            return;
        }

        try
        {
            row.Message = await messageLoader(row.CommitId);
        }
        catch (GitError)
        {
            // The subject is all the todo list holds, so the box shows that and the user can still write the message.
            row.Message = row.Subject;
        }
    }

    /// <summary>Works out which rows may join the one before them, and turns a row that no longer can back into a pick.</summary>
    private void Refresh()
    {
        var keptBefore = false;

        foreach (var row in Rows.Where(row => row.IsCommit))
        {
            row.CanJoin = keptBefore;

            if (!keptBefore && row.NeedsJoinTarget)
            {
                row.Action = RebaseTodoAction.Pick;
            }

            keptBefore |= row.Action != RebaseTodoAction.Drop;
        }

        RaiseState();
    }

    private void RaiseState()
    {
        OnPropertyChanged(nameof(Problem));
        OnPropertyChanged(nameof(CanConfirm));
        OnPropertyChanged(nameof(ResultingCommitCount));
        OnPropertyChanged(nameof(FooterText));
    }
}
