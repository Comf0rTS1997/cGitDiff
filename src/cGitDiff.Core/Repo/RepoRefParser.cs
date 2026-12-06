using System.Globalization;
using System.Text;
using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>Parses for-each-ref records (NUL-separated fields, one per line) into a RepoRefs snapshot.</summary>
public sealed class RepoRefParser
{
    public const string Format =
        "%(objectname)%00%(refname)%00%(*objectname)%00%(upstream)%00%(upstream:short)%00%(upstream:track,nobracket)%00"
        + "%(HEAD)%00%(worktreepath)%00%(creatordate:unix)%00%(symref)%00%(subject)";

    private const string RemoteHeadName = "HEAD";
    private const byte CurrentMarker = (byte)'*';
    private const char RemoteSeparator = '/';

    private static ReadOnlySpan<byte> LocalPrefix => "refs/heads/"u8;

    private static ReadOnlySpan<byte> RemotePrefix => "refs/remotes/"u8;

    private static ReadOnlySpan<byte> TagPrefix => "refs/tags/"u8;

    private static ReadOnlySpan<byte> GoneText => "gone"u8;

    private static ReadOnlySpan<byte> AheadText => "ahead "u8;

    private static ReadOnlySpan<byte> BehindText => "behind "u8;

    private readonly List<LocalBranchInfo> branches = [];
    private readonly List<RemoteBranchInfo> remoteBranches = [];
    private readonly List<TagInfo> tags = [];
    private readonly List<string> remoteHeadTargets = [];

    public void Add(ReadOnlySpan<byte> record)
    {
        ReadOnlySpan<byte> rest = record;
        ReadOnlySpan<byte> objectName = NextField(ref rest);
        ReadOnlySpan<byte> refName = NextField(ref rest);
        ReadOnlySpan<byte> peeled = NextField(ref rest);
        _ = NextField(ref rest);
        ReadOnlySpan<byte> upstreamShort = NextField(ref rest);
        ReadOnlySpan<byte> track = NextField(ref rest);
        ReadOnlySpan<byte> headMarker = NextField(ref rest);
        ReadOnlySpan<byte> worktreePath = NextField(ref rest);
        ReadOnlySpan<byte> date = NextField(ref rest);
        ReadOnlySpan<byte> symref = NextField(ref rest);
        ReadOnlySpan<byte> subject = NextField(ref rest);

        if (!GitObjectId.TryParse(objectName, out GitObjectId id))
        {
            return;
        }

        DateTimeOffset when = ParseDate(date);

        if (refName.StartsWith(LocalPrefix))
        {
            branches.Add(CreateBranch(refName, id, upstreamShort, track, headMarker, worktreePath, when));
        }
        else if (refName.StartsWith(RemotePrefix))
        {
            AddRemote(refName, id, symref, when);
        }
        else if (refName.StartsWith(TagPrefix))
        {
            tags.Add(CreateTag(refName, id, peeled, subject, when));
        }
    }

    public RepoRefs Build(RepoHeadInfo headFile)
    {
        return Build(headFile, null);
    }

    public RepoRefs Build(RepoHeadInfo headFile, string? configuredDefaultBranch)
    {
        RepoHeadInfo head = ResolveHead(headFile);
        return new RepoRefs(branches, remoteBranches, tags, head, ResolveDefaultBranch(configuredDefaultBranch))
        {
            ConfiguredDefaultBranch = configuredDefaultBranch,
            AutoDefaultBranch = ResolveDefaultBranch(null),
        };
    }

    private static LocalBranchInfo CreateBranch(
        ReadOnlySpan<byte> refName,
        GitObjectId id,
        ReadOnlySpan<byte> upstreamShort,
        ReadOnlySpan<byte> track,
        ReadOnlySpan<byte> headMarker,
        ReadOnlySpan<byte> worktreePath,
        DateTimeOffset when)
    {
        string name = GitRecord.Decode(refName[RepoRefNames.LocalBranchPrefix.Length..]);
        string? upstream = upstreamShort.IsEmpty ? null : GitRecord.Decode(upstreamShort);
        (int ahead, int behind, bool gone) = ParseTrack(track);
        string? worktree = worktreePath.IsEmpty ? null : Path.GetFullPath(GitRecord.Decode(worktreePath));
        bool current = !headMarker.IsEmpty && headMarker[0] == CurrentMarker;
        return new LocalBranchInfo(name, id, current, upstream, ahead, behind, gone, worktree, when);
    }

    private void AddRemote(ReadOnlySpan<byte> refName, GitObjectId id, ReadOnlySpan<byte> symref, DateTimeOffset when)
    {
        string name = GitRecord.Decode(refName[RepoRefNames.RemoteBranchPrefix.Length..]);
        int slash = name.IndexOf(RemoteSeparator);

        if (slash < 0)
        {
            return;
        }

        string remote = name[..slash];

        if (name.AsSpan(slash + 1).SequenceEqual(RemoteHeadName))
        {
            remoteHeadTargets.Add(symref.IsEmpty ? string.Empty : GitRecord.Decode(symref));
            return;
        }

        remoteBranches.Add(new RemoteBranchInfo(name, remote, id, when));
    }

    private static TagInfo CreateTag(ReadOnlySpan<byte> refName, GitObjectId id, ReadOnlySpan<byte> peeled, ReadOnlySpan<byte> subject, DateTimeOffset when)
    {
        string name = GitRecord.Decode(refName[RepoRefNames.TagPrefix.Length..]);
        bool annotated = GitObjectId.TryParse(peeled, out GitObjectId commit);
        return new TagInfo(name, id, annotated ? commit : id, annotated, GitRecord.Decode(subject), when);
    }

    private RepoHeadInfo ResolveHead(RepoHeadInfo headFile)
    {
        LocalBranchInfo? current = branches.Find(b => b.IsCurrent);

        if (current is not null)
        {
            return new RepoHeadInfo(current.Name, current.Id);
        }

        if (headFile.BranchName is null)
        {
            return headFile;
        }

        LocalBranchInfo? branch = branches.Find(b => b.Name == headFile.BranchName);
        return branch is null ? headFile : headFile with { Id = branch.Id };
    }

    private string? ResolveDefaultBranch(string? configured)
    {
        return RepoDefaultBranch.Resolve(remoteHeadTargets, branches, remoteBranches, configured);
    }

    private static (int Ahead, int Behind, bool Gone) ParseTrack(ReadOnlySpan<byte> track)
    {
        if (track.IsEmpty)
        {
            return (0, 0, false);
        }

        if (track.SequenceEqual(GoneText))
        {
            return (0, 0, true);
        }

        return (ReadCountAfter(track, AheadText), ReadCountAfter(track, BehindText), false);
    }

    private static int ReadCountAfter(ReadOnlySpan<byte> text, ReadOnlySpan<byte> label)
    {
        int index = text.IndexOf(label);

        if (index < 0)
        {
            return 0;
        }

        ReadOnlySpan<byte> digits = text[(index + label.Length)..];
        int length = 0;

        while (length < digits.Length && digits[length] is >= (byte)'0' and <= (byte)'9')
        {
            length++;
        }

        return int.TryParse(digits[..length], NumberStyles.None, CultureInfo.InvariantCulture, out int count) ? count : 0;
    }

    private static DateTimeOffset ParseDate(ReadOnlySpan<byte> unixSeconds)
    {
        return long.TryParse(unixSeconds, NumberStyles.None, CultureInfo.InvariantCulture, out long seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : DateTimeOffset.UnixEpoch;
    }

    private static ReadOnlySpan<byte> NextField(ref ReadOnlySpan<byte> rest)
    {
        int index = rest.IndexOf(GitRecord.NulSeparator);

        if (index < 0)
        {
            ReadOnlySpan<byte> last = rest;
            rest = default;
            return last;
        }

        ReadOnlySpan<byte> field = rest[..index];
        rest = rest[(index + 1)..];
        return field;
    }
}
