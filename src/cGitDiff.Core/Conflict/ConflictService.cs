using System.Text;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;

namespace cGitDiff.Core.Conflict;

/// <summary>Reads conflicts from the index stages and the working file and resolves them with plain git commands.</summary>
public sealed class ConflictService : IConflictService
{
    private const int BinaryProbeLength = 8000;
    private const string ToolSwitch = "--tool=";
    private const string OursSwitch = "--ours";
    private const string TheirsSwitch = "--theirs";
    private const string LiteralPathspecs = "--literal-pathspecs";
    private const string GitlinkMode = "160000";
    private const string NoSuchSideMessage = "The submodule '{0}' has no commit on that side.";
    private const string EscapesRepositoryMessage = "The path '{0}' is not inside the repository.";

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly UTF8Encoding PlainUtf8 = new(false);

    private readonly IGitClientFactory clients;

    public ConflictService(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<IReadOnlyList<ConflictFileEntry>> ListAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        var stages = await ReadStagesAsync(repo, null, cancellationToken).ConfigureAwait(false);
        return stages.Select(pair => new ConflictFileEntry(pair.Key, ConflictStageParser.KindOf(pair.Value.Stages), pair.Value.IsGitlink)).ToList();
    }

    public async Task<ConflictFileContent> ReadAsync(RepoContext repo, string path, CancellationToken cancellationToken)
    {
        var relative = Normalize(path);
        var info = (await ReadStagesAsync(repo, relative, cancellationToken).ConfigureAwait(false)).FirstOrDefault().Value ?? ConflictStageInfo.Empty;
        var stages = info.Stages;

        if (stages == ConflictStages.None)
        {
            return new ConflictFileContent(relative, StatusConflictKind.None, false, false, null, null, null, null, null, null);
        }

        if (info.IsGitlink)
        {
            return new ConflictFileContent(relative, ConflictStageParser.KindOf(stages), false, true, info.BaseId, info.OursId, info.TheirsId, null, null, null);
        }

        var baseRead = ReadStageAsync(repo, relative, stages, ConflictStages.Base, ConflictStageParser.BaseStage, cancellationToken);
        var oursRead = ReadStageAsync(repo, relative, stages, ConflictStages.Ours, ConflictStageParser.OursStage, cancellationToken);
        var theirsRead = ReadStageAsync(repo, relative, stages, ConflictStages.Theirs, ConflictStageParser.TheirsStage, cancellationToken);
        var working = await ReadWorkingFileAsync(repo, relative, cancellationToken).ConfigureAwait(false);
        var blobs = await Task.WhenAll(baseRead, oursRead, theirsRead).ConfigureAwait(false);
        var isBinary = blobs.Any(blob => blob is not null && IsBinary(blob)) || (working is not null && IsBinary(working));

        var (document, error) = isBinary || working is null ? (null, null) : TryParse(StrictUtf8.GetString(working));

        return new ConflictFileContent(
            relative,
            ConflictStageParser.KindOf(stages),
            isBinary,
            false,
            Text(blobs[0], isBinary),
            Text(blobs[1], isBinary),
            Text(blobs[2], isBinary),
            Text(working, isBinary),
            document,
            error);
    }

    public async Task MarkResolvedAsync(RepoContext repo, string path, string resolvedText, CancellationToken cancellationToken)
    {
        var relative = Normalize(path);
        await File.WriteAllTextAsync(FullPath(repo, relative), resolvedText, PlainUtf8, cancellationToken).ConfigureAwait(false);
        await RunAsync(repo, cancellationToken, "add", "--", relative).ConfigureAwait(false);
    }

    public async Task TakeAsync(RepoContext repo, string path, ConflictSide side, CancellationToken cancellationToken)
    {
        var relative = Normalize(path);
        var info = (await ReadStagesAsync(repo, relative, cancellationToken).ConfigureAwait(false)).FirstOrDefault().Value ?? ConflictStageInfo.Empty;

        if (info.IsGitlink)
        {
            await TakeGitlinkAsync(repo, relative, side == ConflictSide.Ours ? info.OursId : info.TheirsId, cancellationToken).ConfigureAwait(false);
            return;
        }

        await RunAsync(repo, cancellationToken, "checkout", side == ConflictSide.Ours ? OursSwitch : TheirsSwitch, "--", relative).ConfigureAwait(false);
        await RunAsync(repo, cancellationToken, "add", "--", relative).ConfigureAwait(false);
    }

    public Task KeepAsync(RepoContext repo, string path, CancellationToken cancellationToken)
    {
        return RunAsync(repo, cancellationToken, "add", "--", Normalize(path));
    }

    public Task DeleteAsync(RepoContext repo, string path, CancellationToken cancellationToken)
    {
        return RunAsync(repo, cancellationToken, "rm", "--quiet", "--", Normalize(path));
    }

    public Task LaunchMergeToolAsync(RepoContext repo, string path, string? tool, CancellationToken cancellationToken)
    {
        var relative = Normalize(path);
        return string.IsNullOrWhiteSpace(tool)
            ? RunAsync(repo, cancellationToken, "mergetool", "--no-prompt", "--", relative)
            : RunAsync(repo, cancellationToken, "mergetool", "--no-prompt", ToolSwitch + tool.Trim(), "--", relative);
    }

    /// <summary>Points the submodule entry at the commit of one side without touching the submodule's own checkout.</summary>
    private Task TakeGitlinkAsync(RepoContext repo, string path, string? commit, CancellationToken cancellationToken)
    {
        if (commit is null)
        {
            throw new GitError([], GitError.NotStartedExitCode, string.Empty, string.Format(NoSuchSideMessage, path));
        }

        return RunAsync(repo, cancellationToken, "update-index", "--add", "--cacheinfo", $"{GitlinkMode},{commit},{path}");
    }

    private static string Normalize(string path)
    {
        var slashed = path.Replace('\\', '/');

        if (slashed.Length == 0 || Path.IsPathRooted(slashed) || slashed.Split('/').Contains(".."))
        {
            throw new ArgumentException(string.Format(EscapesRepositoryMessage, path), nameof(path));
        }

        return slashed;
    }

    private static string FullPath(RepoContext repo, string relative)
    {
        return Path.Combine(repo.WorktreeRoot, relative.Replace('/', Path.DirectorySeparatorChar));
    }

    private static bool IsBinary(byte[] content)
    {
        var probe = content.AsSpan(0, Math.Min(content.Length, BinaryProbeLength));

        if (probe.Contains((byte)0))
        {
            return true;
        }

        try
        {
            StrictUtf8.GetCharCount(content);
            return false;
        }
        catch (DecoderFallbackException)
        {
            return true;
        }
    }

    private static (ConflictDocument? Document, string? Error) TryParse(string text)
    {
        try
        {
            return (ConflictDocument.Parse(text), null);
        }
        catch (InvalidDataException error)
        {
            return (null, error.Message);
        }
    }

    private static string? Text(byte[]? content, bool isBinary)
    {
        return content is null || isBinary ? null : StrictUtf8.GetString(content);
    }

    private async Task<IReadOnlyList<KeyValuePair<string, ConflictStageInfo>>> ReadStagesAsync(RepoContext repo, string? path, CancellationToken cancellationToken)
    {
        var arguments = path is null ? new[] { LiteralPathspecs, "ls-files", "-u", "-z" } : [LiteralPathspecs, "ls-files", "-u", "-z", "--", path];
        var result = await clients.For(repo).RunAsync(repo.ReadRequest(arguments), cancellationToken).ConfigureAwait(false);
        return ConflictStageParser.Parse(result.StdoutText);
    }

    private async Task<byte[]?> ReadStageAsync(RepoContext repo, string path, ConflictStages present, ConflictStages wanted, int stage, CancellationToken cancellationToken)
    {
        if (!present.HasFlag(wanted))
        {
            return null;
        }

        var request = repo.ReadRequest("cat-file", "blob", $":{stage}:{path}");
        var result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.Stdout.ToArray();
    }

    private static async Task<byte[]?> ReadWorkingFileAsync(RepoContext repo, string path, CancellationToken cancellationToken)
    {
        var full = FullPath(repo, path);
        return File.Exists(full) ? await File.ReadAllBytesAsync(full, cancellationToken).ConfigureAwait(false) : null;
    }

    private Task RunAsync(RepoContext repo, CancellationToken cancellationToken, params string[] arguments)
    {
        return clients.For(repo).RunAsync(repo.WriteRequest([LiteralPathspecs, .. arguments]), cancellationToken);
    }
}
