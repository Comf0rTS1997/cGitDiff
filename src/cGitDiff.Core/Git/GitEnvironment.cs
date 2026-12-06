using System.Text.RegularExpressions;

namespace cGitDiff.Core.Git;

/// <summary>Locates git.exe and holds the process-wide settings every git call shares.</summary>
public sealed partial class GitEnvironment
{
    private const string GitExecutable = "git.exe";
    private const string ProgramFilesGitCmd = @"Git\cmd";
    private const string PathVariable = "PATH";
    private const int LfsMissingExitCode = 1;

    private readonly Dictionary<string, string> extraVariables = new(StringComparer.OrdinalIgnoreCase);
    private readonly object gate = new();
    private string? gitPathOverride;
    private string? resolvedGitPath;

    public string? GitPathOverride
    {
        get
        {
            lock (gate)
            {
                return gitPathOverride;
            }
        }

        set
        {
            lock (gate)
            {
                gitPathOverride = string.IsNullOrWhiteSpace(value) ? null : value;
                resolvedGitPath = null;
            }
        }
    }

    public string? AskPassPath { get; set; }

    public Version? GitVersion { get; private set; }

    public string? LfsVersion { get; private set; }

    public string GitPath
    {
        get
        {
            lock (gate)
            {
                return resolvedGitPath ??= Locate(gitPathOverride);
            }
        }
    }

    public IReadOnlyDictionary<string, string> ExtraVariables
    {
        get
        {
            lock (gate)
            {
                return new Dictionary<string, string>(extraVariables, StringComparer.OrdinalIgnoreCase);
            }
        }
    }

    public void SetVariable(string name, string value)
    {
        lock (gate)
        {
            extraVariables[name] = value;
        }
    }

    /// <summary>Reads the git and git-lfs versions through a client, so the calls show up in the command log.</summary>
    public async Task ProbeAsync(IGitClient client, CancellationToken cancellationToken)
    {
        string probeDirectory = Path.GetTempPath();
        GitResult version = await client.RunAsync(GitRequest.Read(probeDirectory, "--version"), cancellationToken).ConfigureAwait(false);
        GitVersion = ParseGitVersion(version.StdoutText);

        GitRequest lfsRequest = GitRequest.Read(probeDirectory, "lfs", "version") with { AcceptedExitCodes = [LfsMissingExitCode] };
        GitResult lfs = await client.RunAsync(lfsRequest, cancellationToken).ConfigureAwait(false);
        LfsVersion = lfs.ExitCode == 0 ? ParseLfsVersion(lfs.StdoutText) : null;
    }

    internal static Version? ParseGitVersion(string text)
    {
        Match match = GitVersionPattern().Match(text);
        return match.Success ? Version.Parse(match.Groups["version"].Value) : null;
    }

    internal static string? ParseLfsVersion(string text)
    {
        Match match = LfsVersionPattern().Match(text);
        return match.Success ? match.Groups["version"].Value : null;
    }

    private static string Locate(string? overridePath)
    {
        if (overridePath is not null)
        {
            return File.Exists(overridePath)
                ? overridePath
                : throw new GitError([], GitError.NotStartedExitCode, string.Empty, $"The configured git path does not exist: {overridePath}");
        }

        return FindOnPath() ?? FindInProgramFiles()
            ?? throw new GitError([], GitError.NotStartedExitCode, string.Empty, "Git for Windows was not found. Install it or set its path in Settings.");
    }

    private static string? FindOnPath()
    {
        string? path = Environment.GetEnvironmentVariable(PathVariable);

        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        foreach (string directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string candidate = Path.Combine(directory, GitExecutable);

            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string? FindInProgramFiles()
    {
        string candidate = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), ProgramFilesGitCmd, GitExecutable);
        return File.Exists(candidate) ? candidate : null;
    }

    [GeneratedRegex(@"git version (?<version>\d+\.\d+\.\d+)")]
    private static partial Regex GitVersionPattern();

    [GeneratedRegex(@"git-lfs/(?<version>[\w.\-]+)")]
    private static partial Regex LfsVersionPattern();
}
