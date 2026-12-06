using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Patch;

/// <summary>What a git am would do with a mailbox: how many patches it holds and why the series stops, if it does.</summary>
internal sealed record PatchAmPreviewResult(int PatchCount, string? Problem);

/// <summary>Tries a mailbox the way git am would: split it, read each mail, and apply the patches one after another to a scratch index.</summary>
internal sealed class PatchAmPreview
{
    private const string FolderPrefix = "cgitdiff-am-";
    private const string MessagesFolder = "messages";
    private const string ObjectsFolder = "objects";
    private const string IndexFile = "index";
    private const string IndexVariable = "GIT_INDEX_FILE";
    private const string ObjectVariable = "GIT_OBJECT_DIRECTORY";
    private const string AlternatesVariable = "GIT_ALTERNATE_OBJECT_DIRECTORIES";
    private const string SubjectPrefix = "Subject:";
    private const int DifferenceExitCode = 1;
    private const int MissingExitCode = 1;
    private const char LineFeed = '\n';

    private readonly IGitClientFactory clients;
    private readonly string tempRoot;

    public PatchAmPreview(IGitClientFactory clients, string tempRoot)
    {
        this.clients = clients;
        this.tempRoot = tempRoot;
    }

    public async Task<PatchAmPreviewResult> RunAsync(RepoContext repo, string mailbox, CancellationToken cancellationToken)
    {
        string root = Path.Combine(tempRoot, FolderPrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, MessagesFolder));
        Directory.CreateDirectory(Path.Combine(root, ObjectsFolder));

        try
        {
            return await PreviewAsync(repo, mailbox, root, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            DeleteFolder(root);
        }
    }

    private static void DeleteFolder(string root)
    {
        foreach (FileInfo file in new DirectoryInfo(root).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            file.Attributes = FileAttributes.Normal;
        }

        Directory.Delete(root, true);
    }

    private static string SubjectOf(string mailInfo)
    {
        string line = mailInfo.Split(LineFeed).FirstOrDefault(candidate => candidate.StartsWith(SubjectPrefix, StringComparison.Ordinal)) ?? string.Empty;
        return line[SubjectPrefix.Length..].Trim();
    }

    private static string Describe(int number, int count, string subject, string message)
    {
        string name = subject.Length == 0 ? string.Empty : $" ({subject})";
        return $"Patch {number} of {count}{name}: {message}";
    }

    private async Task<PatchAmPreviewResult> PreviewAsync(RepoContext repo, string mailbox, string root, CancellationToken cancellationToken)
    {
        IGitClient client = clients.For(repo);
        string messages = Path.Combine(root, MessagesFolder);
        int count;

        try
        {
            GitResult split = await client.RunAsync(repo.ReadRequest("mailsplit", "-o" + messages, mailbox), cancellationToken).ConfigureAwait(false);
            count = int.Parse(split.StdoutText.Trim(), System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (GitError unreadable)
        {
            return new PatchAmPreviewResult(0, $"git cannot read this file as a mailbox of patches: {unreadable.Message}");
        }

        if (count == 0)
        {
            return new PatchAmPreviewResult(0, "The file holds no patches.");
        }

        string? dirty = await FindDirtyIndexAsync(repo, client, cancellationToken).ConfigureAwait(false);
        string? problem = dirty ?? await TrySeriesAsync(repo, client, root, count, cancellationToken).ConfigureAwait(false);
        return new PatchAmPreviewResult(count, problem);
    }

    private async Task<string?> FindDirtyIndexAsync(RepoContext repo, IGitClient client, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("diff", "--cached", "--quiet") with { AcceptedExitCodes = [DifferenceExitCode] };
        GitResult result = await client.RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? null : "The index has staged changes, and git am refuses to start with them. Commit or unstage them first.";
    }

    private async Task<string?> TrySeriesAsync(RepoContext repo, IGitClient client, string root, int count, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, string?> scratch = ScratchEnvironment(repo, root);
        await StartScratchIndexAsync(repo, client, scratch, cancellationToken).ConfigureAwait(false);
        string[] messages = [.. Directory.EnumerateFiles(Path.Combine(root, MessagesFolder)).Order(StringComparer.Ordinal)];

        for (int index = 0; index < messages.Length; index++)
        {
            string? problem = await TryPatchAsync(repo, client, scratch, root, messages[index], index, count, cancellationToken).ConfigureAwait(false);

            if (problem is not null)
            {
                return problem;
            }
        }

        return null;
    }

    private async Task<string?> TryPatchAsync(
        RepoContext repo,
        IGitClient client,
        IReadOnlyDictionary<string, string?> scratch,
        string root,
        string message,
        int index,
        int count,
        CancellationToken cancellationToken)
    {
        int number = index + 1;
        string patch = Path.Combine(root, $"patch{number}");
        string info = Path.Combine(root, $"info{number}");
        byte[] mail = await File.ReadAllBytesAsync(message, cancellationToken).ConfigureAwait(false);
        string subject = string.Empty;

        try
        {
            GitResult read = await client.RunAsync(repo.ReadRequest("mailinfo", info, patch) with { Stdin = mail }, cancellationToken).ConfigureAwait(false);
            subject = SubjectOf(read.StdoutText);

            if (index == 0)
            {
                await client.RunAsync(repo.ReadRequest("apply", "--check", "--index", patch), cancellationToken).ConfigureAwait(false);
            }

            await client.RunAsync(repo.ReadRequest("apply", "--cached", patch) with { Environment = scratch }, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (GitError rejected)
        {
            return Describe(number, count, subject, rejected.Message);
        }
    }

    private async Task StartScratchIndexAsync(RepoContext repo, IGitClient client, IReadOnlyDictionary<string, string?> scratch, CancellationToken cancellationToken)
    {
        GitRequest head = repo.ReadRequest("rev-parse", "--verify", "--quiet", "HEAD") with { AcceptedExitCodes = [MissingExitCode] };
        GitResult resolved = await client.RunAsync(head, cancellationToken).ConfigureAwait(false);
        GitRequest start = resolved.ExitCode == 0 ? repo.ReadRequest("read-tree", "HEAD") : repo.ReadRequest("read-tree", "--empty");
        await client.RunAsync(start with { Environment = scratch }, cancellationToken).ConfigureAwait(false);
    }

    private static Dictionary<string, string?> ScratchEnvironment(RepoContext repo, string root)
    {
        return new Dictionary<string, string?>
        {
            [IndexVariable] = Path.Combine(root, IndexFile),
            [ObjectVariable] = Path.Combine(root, ObjectsFolder),
            [AlternatesVariable] = Path.Combine(repo.CommonDir, ObjectsFolder),
        };
    }
}
