using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Core.Rebase;

namespace cGitDiff.Rebase;

/// <summary>One row of the rebase dialog: a commit with its action, or a line git wrote that the dialog only carries along.</summary>
public sealed partial class RebaseTodoRowViewModel : ObservableObject
{
    private const int ShortIdLength = 7;

    private static readonly RebaseTodoAction[] AllActions = Enum.GetValues<RebaseTodoAction>();
    private static readonly RebaseTodoAction[] JoinlessActions = [RebaseTodoAction.Pick, RebaseTodoAction.Reword, RebaseTodoAction.Edit, RebaseTodoAction.Drop];

    private readonly RebaseTodoLine source;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDropped), nameof(ShowMessage))]
    private RebaseTodoAction action;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MessageSubject))]
    private string? message;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AvailableActions))]
    private bool canJoin;

    public RebaseTodoRowViewModel(RebaseTodoLine source)
    {
        this.source = source;

        if (source is RebaseTodoCommit commit)
        {
            action = commit.Action;
            message = commit.NewMessage;
        }
    }

    /// <summary>The first line of the reworded message, which the row edits in place; the body below it is kept as it is.</summary>
    public string MessageSubject
    {
        get => Message?.Split('\n', 2)[0].TrimEnd('\r') ?? string.Empty;
        set
        {
            var rest = Message is { } text && text.IndexOf('\n') is var at and >= 0 ? text[at..] : string.Empty;
            Message = value.Replace("\r", string.Empty, StringComparison.Ordinal).Replace('\n', ' ') + rest;
        }
    }

    public bool IsCommit => source is RebaseTodoCommit;

    public string CommitId => (source as RebaseTodoCommit)?.CommitId ?? string.Empty;

    public string ShortId => CommitId.Length > ShortIdLength ? CommitId[..ShortIdLength] : CommitId;

    public string Subject => source is RebaseTodoCommit commit ? commit.Subject : ((RebaseTodoPassthrough)source).Text;

    public bool IsDropped => IsCommit && Action == RebaseTodoAction.Drop;

    public bool ShowMessage => IsCommit && Action == RebaseTodoAction.Reword;

    /// <summary>Squash and fixup need a commit before them to join, so they are offered only from the second kept row on.</summary>
    public IReadOnlyList<RebaseTodoAction> AvailableActions => CanJoin ? AllActions : JoinlessActions;

    public bool NeedsJoinTarget => Action is RebaseTodoAction.Squash or RebaseTodoAction.Fixup;

    /// <summary>The line to hand back to git; a reworded row carries the message the user wrote.</summary>
    public RebaseTodoLine ToLine()
    {
        if (source is not RebaseTodoCommit commit)
        {
            return source;
        }

        return commit with
        {
            Action = Action,
            Option = Action == RebaseTodoAction.Fixup ? commit.Option : null,
            NewMessage = Action == RebaseTodoAction.Reword ? Message : null,
        };
    }
}
