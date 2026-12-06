using cGitDiff.Core.Rebase;

namespace cGitDiff.Rebase;

/// <summary>The "--editor &lt;file&gt;" mode: git asks for a commit message while a rebase runs.</summary>
public sealed class RebaseMessageEditorMode : RebaseEditorMode
{
    public RebaseMessageEditorMode()
    {
    }

    internal RebaseMessageEditorMode(Func<string?> pipeName, Func<string, string, string?> fallback)
        : base(pipeName, fallback)
    {
    }

    public override string Switch => RebaseEditorOptions.MessageEditorSwitch;

    protected override string Kind => RebaseEditorProtocol.MessageKind;

    protected override string FallbackTitle => "Commit message";
}
