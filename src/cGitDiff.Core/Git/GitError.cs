namespace cGitDiff.Core.Git;

/// <summary>A git command failed; Message is the first meaningful stderr line.</summary>
public sealed class GitError : Exception
{
    public const int NotStartedExitCode = -1;

    private static readonly string[] IgnoredPrefixes = ["hint:", "warning:"];
    private static readonly string[] StrippedPrefixes = ["fatal: ", "error: "];

    public GitError(IReadOnlyList<string> args, int exitCode, string stderr)
        : base(FirstMeaningfulLine(stderr, exitCode))
    {
        Args = args;
        ExitCode = exitCode;
        Stderr = stderr;
    }

    public GitError(IReadOnlyList<string> args, int exitCode, string stderr, string message)
        : base(message)
    {
        Args = args;
        ExitCode = exitCode;
        Stderr = stderr;
    }

    public IReadOnlyList<string> Args { get; }

    public int ExitCode { get; }

    public string Stderr { get; }

    private static string FirstMeaningfulLine(string stderr, int exitCode)
    {
        foreach (string raw in stderr.Split('\n'))
        {
            string line = raw.Trim();

            if (line.Length == 0 || StartsWithAny(line, IgnoredPrefixes))
            {
                continue;
            }

            return StripPrefix(line);
        }

        return $"git exited with code {exitCode}.";
    }

    private static bool StartsWithAny(string line, string[] prefixes)
    {
        foreach (string prefix in prefixes)
        {
            if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string StripPrefix(string line)
    {
        foreach (string prefix in StrippedPrefixes)
        {
            if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return line[prefix.Length..];
            }
        }

        return line;
    }
}
