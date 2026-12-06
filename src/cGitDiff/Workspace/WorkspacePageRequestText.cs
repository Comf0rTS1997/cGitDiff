using cGitDiff.Changes;
using cGitDiff.Conflict;
using cGitDiff.Core.Git;
using cGitDiff.History;

namespace cGitDiff.Workspace;

/// <summary>The text form of the page requests of the built-in pages, so the file or commit selected on a page survives a worktree switch and a restart.</summary>
public static class WorkspacePageRequestText
{
    private const string CommitPrefix = "c:";
    private const string RefPrefix = "r:";

    /// <summary>The saved text of a parameter, or null when it has none.</summary>
    public static string? ToText(object? parameter)
    {
        return parameter switch
        {
            string text => text,
            IWorkspacePageRequestText request => request.ToPageText(),
            ChangesPageRequest { Path: { Length: > 0 } path } => path,
            ConflictPageRequest { Path: { Length: > 0 } path } => path,
            HistoryPageRequest { CommitId: { } id } when !id.IsEmpty => CommitPrefix + id,
            HistoryPageRequest { RefName: { Length: > 0 } name } => RefPrefix + name,
            _ => null,
        };
    }

    /// <summary>The request a built-in page reads from saved text; null for a page without a text form or text that no longer parses.</summary>
    public static object? Parse(string pageId, string text)
    {
        if (text.Length == 0)
        {
            return null;
        }

        if (pageId == WorkspacePageKeys.Changes.Id)
        {
            return new ChangesPageRequest(text);
        }

        if (pageId == WorkspacePageKeys.Conflict.Id)
        {
            return new ConflictPageRequest(text);
        }

        return pageId == WorkspacePageKeys.History.Id ? ParseHistory(text) : null;
    }

    private static HistoryPageRequest? ParseHistory(string text)
    {
        if (text.StartsWith(RefPrefix, StringComparison.Ordinal) && text.Length > RefPrefix.Length)
        {
            return new HistoryPageRequest(null, text[RefPrefix.Length..]);
        }

        if (text.StartsWith(CommitPrefix, StringComparison.Ordinal) && GitObjectId.TryParse(text.AsSpan(CommitPrefix.Length), out var id))
        {
            return new HistoryPageRequest(id, null);
        }

        return null;
    }
}
