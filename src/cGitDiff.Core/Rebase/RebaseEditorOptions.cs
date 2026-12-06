namespace cGitDiff.Core.Rebase;

/// <summary>The shell commands git runs as its sequence editor and message editor; git passes the file path as the last argument.</summary>
public sealed record RebaseEditorOptions(string SequenceEditorCommand, string MessageEditorCommand)
{
    public const string SequenceEditorSwitch = "--sequence-editor";
    public const string MessageEditorSwitch = "--editor";

    /// <summary>Both editors are the app itself in its editor modes; the path goes in quotes with forward slashes because git runs the command through sh.</summary>
    public static RebaseEditorOptions ForExecutable(string executablePath)
    {
        var quoted = '"' + executablePath.Replace('\\', '/') + '"';
        return new RebaseEditorOptions(quoted + ' ' + SequenceEditorSwitch, quoted + ' ' + MessageEditorSwitch);
    }
}
