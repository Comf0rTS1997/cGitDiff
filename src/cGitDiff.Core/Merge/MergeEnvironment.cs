namespace cGitDiff.Core.Merge;

/// <summary>Environment overrides that keep git from opening an editor during a non-interactive operation.</summary>
internal static class MergeEnvironment
{
    private const string EditorVariable = "GIT_EDITOR";
    private const string MergeAutoEditVariable = "GIT_MERGE_AUTOEDIT";
    private const string NoEditorCommand = "true";
    private const string AutoEditOff = "no";

    public static readonly IReadOnlyDictionary<string, string?> NoEditor = new Dictionary<string, string?>
    {
        [EditorVariable] = NoEditorCommand,
        [MergeAutoEditVariable] = AutoEditOff,
    };
}
