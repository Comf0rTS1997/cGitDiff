namespace cGitDiff.Core.Git;

/// <summary>One git invocation: arguments, access mode and the optional stdin, environment and progress sink.</summary>
public sealed record GitRequest
{
    public required string WorkingDirectory { get; init; }

    public required IReadOnlyList<string> Args { get; init; }

    public required GitAccess Access { get; init; }

    public byte[]? Stdin { get; init; }

    public IReadOnlyDictionary<string, string?>? Environment { get; init; }

    public GitDelimiter Delimiter { get; init; } = GitDelimiter.None;

    public IProgress<GitProgress>? Progress { get; init; }

    public IReadOnlyCollection<int>? AcceptedExitCodes { get; init; }

    /// <summary>Lets a cancel kill a running write; off by default because a killed git leaves .git/index.lock behind.</summary>
    public bool CancelKillsWrite { get; init; }

    /// <summary>Runs without any prompt: no askpass helper, no credential manager window and no terminal question.</summary>
    public bool NonInteractive { get; init; }

    /// <summary>True when a cancel may kill the process; only a pure read or an explicitly opted-in write can be killed safely.</summary>
    public bool CancelKillsProcess => Access == GitAccess.Read || CancelKillsWrite;

    public static GitRequest Read(string workingDirectory, params string[] args)
    {
        return new GitRequest { WorkingDirectory = workingDirectory, Args = args, Access = GitAccess.Read };
    }

    public static GitRequest Write(string workingDirectory, params string[] args)
    {
        return new GitRequest { WorkingDirectory = workingDirectory, Args = args, Access = GitAccess.Write };
    }

    public bool Accepts(int exitCode)
    {
        return exitCode == 0 || (AcceptedExitCodes?.Contains(exitCode) ?? false);
    }
}
