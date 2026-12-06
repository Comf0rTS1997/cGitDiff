namespace cGitDiff.Workspace;

/// <summary>A page parameter that can be written as text, so the page it opens is restored after a restart.</summary>
public interface IWorkspacePageRequestText
{
    string ToPageText();
}
