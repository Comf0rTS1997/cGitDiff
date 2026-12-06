using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Staging;

/// <summary>Changes the index and the working tree through git, passing path lists on stdin so thousands of paths never hit the command line limit.</summary>
public sealed class StagingService : IStagingService
{
    private const string LiteralPathspecs = "--literal-pathspecs";
    private const string PathspecFromStdin = "--pathspec-from-file=-";
    private const string PathspecFileNul = "--pathspec-file-nul";
    private const string InfoFolder = "info";
    private const string ExcludeFile = "exclude";
    private const string GitIgnoreFile = ".gitignore";
    private const string MissingSuffix = " missing";
    private const string IndexLookupPrefix = ":0:";
    private const string QuotePathOff = "core.quotepath=false";
    private const int NotFoundExitCode = 1;
    private const byte Nul = 0;

    private static readonly StagingCleanOptions DefaultCleanOptions = new(true, false);

    private readonly IGitClientFactory clients;

    public StagingService(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public Task StageAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        return RunPathCommandAsync(repo, paths, ["add"], cancellationToken);
    }

    public async Task UnstageAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        if (paths.Count == 0)
        {
            return;
        }

        string[] command = await HasHeadAsync(repo, cancellationToken).ConfigureAwait(false) ? ["restore", "--staged"] : ["rm", "--cached", "-f", "-q"];
        await RunPathCommandAsync(repo, paths, command, cancellationToken).ConfigureAwait(false);
    }

    public async Task StageAllAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        await clients.For(repo).RunAsync(repo.WriteRequest("add", "--all"), cancellationToken).ConfigureAwait(false);
    }

    public async Task UnstageAllAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        IGitClient client = clients.For(repo);

        if (!await HasHeadAsync(repo, cancellationToken).ConfigureAwait(false))
        {
            await client.RunAsync(repo.WriteRequest("rm", "-r", "--cached", "-f", "--ignore-unmatch", "-q", "--", "."), cancellationToken).ConfigureAwait(false);
            return;
        }

        // Conflicted paths are left out because restoring them would silently resolve the conflict.
        GitResult staged = await client.RunAsync(
            repo.ReadRequest("diff", "--cached", "--name-only", "-z", "--no-renames", "--diff-filter=ACDMRTX"),
            cancellationToken).ConfigureAwait(false);
        string[] stagedPaths = SplitNul(staged.Stdout.Span);
        await RunPathCommandAsync(repo, stagedPaths, ["restore", "--staged"], cancellationToken).ConfigureAwait(false);
    }

    public async Task DiscardAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        if (paths.Count == 0)
        {
            return;
        }

        (List<string> tracked, List<string> untracked) = await SplitTrackedAsync(repo, paths, cancellationToken).ConfigureAwait(false);
        await RunPathCommandAsync(repo, tracked, ["restore", "--worktree"], cancellationToken).ConfigureAwait(false);
        await CleanAsync(repo, untracked, DefaultCleanOptions, cancellationToken).ConfigureAwait(false);
    }

    public async Task DiscardAllUnstagedAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        await clients.For(repo).RunAsync(repo.WriteRequest("restore", "--worktree", "--ignore-unmerged", "--", "."), cancellationToken).ConfigureAwait(false);
    }

    public async Task ApplyPatchAsync(RepoContext repo, string patch, StagingPatchApplyTarget target, bool reverse, CancellationToken cancellationToken)
    {
        var args = new List<string> { "apply", "--recount", "--whitespace=nowarn" };

        if (target == StagingPatchApplyTarget.Index)
        {
            args.Add("--cached");
        }

        if (reverse)
        {
            args.Add("--reverse");
        }

        args.Add("-");
        GitRequest request = repo.WriteRequest([.. args]) with { Stdin = StagingPatchText.ToBytes(patch) };
        await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> PreviewCleanAsync(RepoContext repo, StagingCleanOptions options, CancellationToken cancellationToken)
    {
        var args = new List<string> { "-c", QuotePathOff, "clean", "--dry-run" };
        AddCleanOptions(args, options);
        GitResult result = await clients.For(repo).RunAsync(repo.ReadRequest([.. args]), cancellationToken).ConfigureAwait(false);
        return StagingCleanOutput.Parse(result.Stdout.Span);
    }

    public Task CleanAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        return CleanAsync(repo, paths, DefaultCleanOptions, cancellationToken);
    }

    public async Task CleanAsync(RepoContext repo, IReadOnlyList<string> paths, StagingCleanOptions options, CancellationToken cancellationToken)
    {
        IGitClient client = clients.For(repo);

        foreach (string[] batch in StagingPathList.ToArgumentBatches(paths))
        {
            var args = new List<string> { LiteralPathspecs, "clean", "--force", "--quiet" };
            AddCleanOptions(args, options);
            args.Add("--");
            args.AddRange(batch);
            await client.RunAsync(repo.WriteRequest([.. args]), cancellationToken).ConfigureAwait(false);
        }
    }

    public Task AddIgnorePatternAsync(RepoContext repo, string pattern, CancellationToken cancellationToken)
    {
        return AddIgnorePatternAsync(repo, pattern, StagingIgnoreTarget.GitIgnore, cancellationToken);
    }

    public Task AddIgnorePatternAsync(RepoContext repo, string pattern, StagingIgnoreTarget target, CancellationToken cancellationToken)
    {
        string path = target == StagingIgnoreTarget.GitIgnore
            ? Path.Combine(repo.WorktreeRoot, GitIgnoreFile)
            : Path.Combine(repo.CommonDir, InfoFolder, ExcludeFile);
        return StagingIgnoreFile.AppendAsync(path, pattern, cancellationToken);
    }

    private static void AddCleanOptions(List<string> args, StagingCleanOptions options)
    {
        if (options.IncludeDirectories)
        {
            args.Add("-d");
        }

        if (options.IncludeIgnored)
        {
            args.Add("-x");
        }
    }

    private static string[] SplitNul(ReadOnlySpan<byte> output)
    {
        var items = new List<string>();
        ReadOnlySpan<byte> rest = output;

        while (!rest.IsEmpty)
        {
            int end = rest.IndexOf(Nul);
            ReadOnlySpan<byte> item = end < 0 ? rest : rest[..end];
            rest = end < 0 ? default : rest[(end + 1)..];
            items.Add(GitRecord.Decode(item));
        }

        return [.. items];
    }

    private async Task RunPathCommandAsync(RepoContext repo, IReadOnlyList<string> paths, string[] command, CancellationToken cancellationToken)
    {
        if (paths.Count == 0)
        {
            return;
        }

        string[] args = [LiteralPathspecs, .. command, PathspecFromStdin, PathspecFileNul];
        GitRequest request = repo.WriteRequest(args) with { Stdin = StagingPathList.ToNulStdin(paths) };
        await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> HasHeadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("rev-parse", "--verify", "--quiet", "HEAD") with { AcceptedExitCodes = [NotFoundExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0;
    }

    private async Task<(List<string> Tracked, List<string> Untracked)> SplitTrackedAsync(
        RepoContext repo,
        IReadOnlyList<string> paths,
        CancellationToken cancellationToken)
    {
        string[] lookups = [.. paths.Select(path => IndexLookupPrefix + path)];
        GitRequest request = repo.ReadRequest("cat-file", "--batch-check", "-Z") with { Stdin = StagingPathList.ToNulStdin(lookups) };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        string[] answers = SplitNul(result.Stdout.Span);

        if (answers.Length != paths.Count)
        {
            throw new InvalidOperationException($"git cat-file answered {answers.Length} of {paths.Count} paths.");
        }

        var tracked = new List<string>();
        var untracked = new List<string>();

        for (int i = 0; i < paths.Count; i++)
        {
            bool missing = answers[i].StartsWith(IndexLookupPrefix, StringComparison.Ordinal) && answers[i].EndsWith(MissingSuffix, StringComparison.Ordinal);
            (missing ? untracked : tracked).Add(paths[i]);
        }

        return (tracked, untracked);
    }
}
