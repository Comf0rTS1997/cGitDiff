namespace cGitDiff.Core.Blame;

/// <summary>A branch, tag or commit the user typed does not resolve; the message is ready to show.</summary>
public sealed class BlameRevisionNotFoundException : Exception
{
    public BlameRevisionNotFoundException(string revision)
        : base($"'{revision}' is not a branch, tag or commit of this repository.")
    {
        Revision = revision;
    }

    public string Revision { get; }
}
