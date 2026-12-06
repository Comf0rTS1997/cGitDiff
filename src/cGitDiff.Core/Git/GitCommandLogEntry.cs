namespace cGitDiff.Core.Git;

/// <summary>One recorded git command with its outcome.</summary>
public sealed record GitCommandLogEntry(
    long Id,
    DateTimeOffset StartedAt,
    string WorkingDirectory,
    IReadOnlyList<string> Args,
    GitAccess Access,
    int? ExitCode,
    TimeSpan Duration,
    string StdoutPreview,
    bool StdoutTruncated,
    string Stderr,
    GitRunState State)
{
    private const string GitCommand = "git";
    private const int EntryOverheadBytes = 512;

    /// <summary>The exact arguments git was started with, including the options every call gets; null when the entry did not come from a run.</summary>
    public IReadOnlyList<string>? LaunchedArgs { get; init; }

    public bool Failed => State == GitRunState.Failed;

    /// <summary>A rough count of the memory the entry holds, which the log uses to stay inside its budget.</summary>
    public long ApproximateBytes => EntryOverheadBytes + ((long)(StdoutPreview.Length + Stderr.Length + WorkingDirectory.Length) * sizeof(char));

    public string CommandLine => string.Join(' ', (LaunchedArgs ?? Args).Select(Quote).Prepend(GitCommand));

    private static string Quote(string arg)
    {
        bool needsQuotes = arg.Length == 0 || arg.AsSpan().IndexOfAny(" \t\"") >= 0;
        return needsQuotes ? $"\"{arg.Replace("\"", "\\\"")}\"" : arg;
    }
}
