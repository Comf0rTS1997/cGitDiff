namespace cGitDiff.Workspace;

/// <summary>Names a page the shell can show; the section says which view selector button stays active for it.</summary>
public readonly record struct WorkspacePageKey(string Id, WorkspaceSection Section);

/// <summary>The pages of the app; wave-2 features register their own view model under the keys declared here.</summary>
public static class WorkspacePageKeys
{
    public static readonly WorkspacePageKey Welcome = new("Welcome", WorkspaceSection.None);

    public static readonly WorkspacePageKey Changes = new("Changes", WorkspaceSection.Changes);

    public static readonly WorkspacePageKey History = new("History", WorkspaceSection.History);

    public static readonly WorkspacePageKey Blame = new("Blame", WorkspaceSection.History);

    public static readonly WorkspacePageKey FileHistory = new("FileHistory", WorkspaceSection.History);

    public static readonly WorkspacePageKey Conflict = new("Conflict", WorkspaceSection.Changes);
}
