using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>One row of the list, made when the row first scrolls into view; a commit row reads the shared store, the other is the uncommitted changes row.</summary>
public sealed class HistoryRowViewModel : ObservableObject
{
    public const int NoCommit = -1;
    private const int MaxVisiblePills = 3;
    private const int ShortShaLength = 7;
    private const string UncommittedFormat = "Uncommitted changes in this worktree ({0})";

    private readonly HistoryRowContext? context;
    private readonly int changeCount;
    private IReadOnlyList<HistoryRefPill>? allPills;
    private bool isSelected;
    private bool isCompared;

    public HistoryRowViewModel(HistoryRowContext context, int commitIndex)
    {
        this.context = context;
        CommitIndex = commitIndex;
    }

    private HistoryRowViewModel(int changeCount)
    {
        CommitIndex = NoCommit;
        this.changeCount = changeCount;
    }

    public int CommitIndex { get; }

    /// <summary>The loaded commits this row reads from, so a list can tell its own rows from those of an earlier load.</summary>
    internal object? Owner => context;

    public bool IsUncommitted => context is null;

    public HistoryGraphLayout? Layout => context?.Layout;

    public GitObjectId Id => context is null ? GitObjectId.Empty : context.Store.IdOf(CommitIndex);

    public string Subject => context is null ? string.Format(UncommittedFormat, changeCount) : context.Store.SubjectOf(CommitIndex);

    public string AuthorName => context is null ? string.Empty : context.Store.AuthorNameOf(CommitIndex);

    public string ShortSha => context is null ? string.Empty : Id.ToShortString(ShortShaLength);

    public string DateText => context is null ? string.Empty : HistoryTimeText.Age(AuthorTime, context.Time.GetUtcNow());

    public string DateTooltip => context is null ? string.Empty : HistoryTimeText.Exact(AuthorTime);

    public bool IsMerge => context is not null && context.Store.ParentCountOf(CommitIndex) > 1;

    public bool IsHead => context is not null && Id == context.Refs.HeadId;

    public int UncommittedCount => changeCount;

    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }

    public bool IsCompared
    {
        get => isCompared;
        set => SetProperty(ref isCompared, value);
    }

    public HistoryBisectRowState BisectState
    {
        get
        {
            if (context is null || !context.Bisect.IsActive)
            {
                return HistoryBisectRowState.Off;
            }

            return context.Bisect.IsInRange(Id) ? HistoryBisectRowState.InRange : HistoryBisectRowState.OutOfRange;
        }
    }

    public IReadOnlyList<HistoryRefPill> VisiblePills => AllPills().Take(MaxVisiblePills).ToList();

    public string? OverflowText => AllPills().Count > MaxVisiblePills ? $"+{AllPills().Count - MaxVisiblePills}" : null;

    public string? OverflowTooltip => AllPills().Count > MaxVisiblePills ? string.Join(Environment.NewLine, AllPills().Skip(MaxVisiblePills).Select(pill => pill.Text)) : null;

    public static HistoryRowViewModel CreateUncommitted(int changeCount)
    {
        return new HistoryRowViewModel(changeCount);
    }

    /// <summary>Reads pills, age and bisect state again after refs, time or the bisect session changed.</summary>
    public void Refresh()
    {
        allPills = null;
        OnPropertyChanged(nameof(VisiblePills));
        OnPropertyChanged(nameof(OverflowText));
        OnPropertyChanged(nameof(OverflowTooltip));
        OnPropertyChanged(nameof(IsHead));
        OnPropertyChanged(nameof(BisectState));
        OnPropertyChanged(nameof(DateText));
    }

    private DateTimeOffset AuthorTime => DateTimeOffset.FromUnixTimeSeconds(context!.Store.AuthorTimeOf(CommitIndex));

    private IReadOnlyList<HistoryRefPill> AllPills()
    {
        if (context is null)
        {
            return [];
        }

        return allPills ??= CollectPills(context);
    }

    private IReadOnlyList<HistoryRefPill> CollectPills(HistoryRowContext source)
    {
        GitObjectId id = Id;
        IReadOnlyList<HistoryRefPill> refs = source.Refs.PillsOf(id);

        if (!source.Bisect.IsActive)
        {
            return refs;
        }

        BisectMark mark = source.Bisect.MarkOf(id);
        return mark == BisectMark.None ? refs : [BisectPill(mark, id), .. refs];
    }

    private static HistoryRefPill BisectPill(BisectMark mark, GitObjectId id)
    {
        string text = mark switch
        {
            BisectMark.Good => "good",
            BisectMark.Bad => "bad",
            BisectMark.Skipped => "skipped",
            BisectMark.Testing => "testing",
            _ => "first bad",
        };

        return new HistoryRefPill(HistoryRefPill.KindOf(mark), text, string.Empty, $"Bisect: {text}", id);
    }
}
