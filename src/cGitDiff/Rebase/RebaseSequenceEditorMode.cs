using cGitDiff.Core.Rebase;

namespace cGitDiff.Rebase;

/// <summary>The "--sequence-editor &lt;file&gt;" mode: git asks for the todo list of an interactive rebase.</summary>
public sealed class RebaseSequenceEditorMode : RebaseEditorMode
{
    public RebaseSequenceEditorMode()
    {
    }

    internal RebaseSequenceEditorMode(Func<string?> pipeName, Func<string, string, string?> fallback)
        : base(pipeName, fallback)
    {
    }

    public override string Switch => RebaseEditorOptions.SequenceEditorSwitch;

    protected override string Kind => RebaseEditorProtocol.TodoKind;

    protected override string FallbackTitle => "Rebase todo list";
}
