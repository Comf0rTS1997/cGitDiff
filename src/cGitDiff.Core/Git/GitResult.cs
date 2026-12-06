using System.Text;

namespace cGitDiff.Core.Git;

/// <summary>The outcome of one finished git process.</summary>
public sealed class GitResult
{
    private string? stdoutText;

    public GitResult(int exitCode, ReadOnlyMemory<byte> stdout, string stderr, TimeSpan duration)
    {
        ExitCode = exitCode;
        Stdout = stdout;
        Stderr = stderr;
        Duration = duration;
    }

    public int ExitCode { get; }

    public ReadOnlyMemory<byte> Stdout { get; }

    public string Stderr { get; }

    public TimeSpan Duration { get; }

    public string StdoutText => stdoutText ??= Encoding.UTF8.GetString(Stdout.Span);
}
