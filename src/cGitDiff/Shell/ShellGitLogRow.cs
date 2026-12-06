using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Core.Git;

namespace cGitDiff.Shell;

/// <summary>One command of the git log drawer; the output stays folded until the user opens it.</summary>
public sealed partial class ShellGitLogRow : ObservableObject
{
    private const string SucceededMark = "✓";
    private const string FailedMark = "✗";
    private const string CancelledMark = "–";
    private const string RunningMark = "…";
    private const string TimeFormat = "HH:mm:ss";
    private const string FolderPlaceholder = ".";

    [ObservableProperty]
    private bool isExpanded;

    public ShellGitLogRow(GitCommandLogEntry entry)
    {
        Entry = entry;
    }

    public GitCommandLogEntry Entry { get; }

    public string CommandLine => Entry.CommandLine;

    public string Time => Entry.StartedAt.ToString(TimeFormat);

    public string Folder => System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(Entry.WorkingDirectory)) is { Length: > 0 } name ? name : FolderPlaceholder;

    public string WorkingDirectory => Entry.WorkingDirectory;

    public bool Failed => Entry.Failed;

    public string Mark => Entry.State switch
    {
        GitRunState.Succeeded => SucceededMark,
        GitRunState.Failed => FailedMark,
        GitRunState.Cancelled => CancelledMark,
        _ => RunningMark,
    };

    public string Duration => Entry.Duration.TotalSeconds < 1 ? $"{Entry.Duration.TotalMilliseconds:0} ms" : $"{Entry.Duration.TotalSeconds:0.0} s";

    public string Summary => Entry.ExitCode is { } code ? $"exit {code} · {Duration}" : Duration;

    public string Stdout => Entry.StdoutTruncated ? Entry.StdoutPreview + Environment.NewLine + "… output truncated" : Entry.StdoutPreview;

    public string Stderr => Entry.Stderr;

    public bool HasOutput => Entry.StdoutPreview.Length > 0 || Entry.Stderr.Length > 0;

    public bool HasStdout => Entry.StdoutPreview.Length > 0;

    public bool HasStderr => Entry.Stderr.Length > 0;
}
