namespace cGitDiff.Core.Git;

/// <summary>How a git process run ended.</summary>
public enum GitRunState
{
    Running,
    Succeeded,
    Failed,
    Cancelled,
    Abandoned,
}

/// <summary>Filled in by the runner when a streamed git process ends, so the caller can log it.</summary>
public sealed class GitStreamOutcome
{
    public GitRunState State { get; internal set; } = GitRunState.Running;

    public int? ExitCode { get; internal set; }

    public string Stderr { get; internal set; } = string.Empty;

    public TimeSpan Duration { get; internal set; }
}
