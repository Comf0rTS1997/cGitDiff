using cGitDiff.Core.Git;

namespace cGitDiff.Core.Status;

/// <summary>Parses `status --porcelain=v2 -z --branch` records one at a time, so output can be streamed straight in.</summary>
public sealed class StatusParser
{
    private const byte Space = (byte)' ';
    private const byte Nul = 0;
    private const byte HeaderMarker = (byte)'#';
    private const byte OrdinaryRecord = (byte)'1';
    private const byte RenamedRecord = (byte)'2';
    private const byte UnmergedRecord = (byte)'u';
    private const byte UntrackedRecord = (byte)'?';
    private const byte IgnoredRecord = (byte)'!';
    private const byte SubmoduleMarker = (byte)'S';
    private const int XyOffset = 2;
    private const int SubmoduleOffset = 5;
    private const int OrdinaryPathSpaces = 8;
    private const int RenamedPathSpaces = 9;
    private const int UnmergedPathSpaces = 10;
    private const int PlainPathOffset = 2;
    private const int AheadBehindParts = 2;
    private const string InitialCommit = "(initial)";
    private const string DetachedHead = "(detached)";
    private const char AheadMarker = '+';
    private const char BehindMarker = '-';

    private static ReadOnlySpan<byte> OidHeader => "# branch.oid "u8;

    private static ReadOnlySpan<byte> HeadHeader => "# branch.head "u8;

    private static ReadOnlySpan<byte> UpstreamHeader => "# branch.upstream "u8;

    private static ReadOnlySpan<byte> AheadBehindHeader => "# branch.ab "u8;

    private readonly List<StatusEntry> entries = [];
    private GitObjectId headId;
    private string? branch;
    private string? upstream;
    private int ahead;
    private int behind;
    private bool sawAheadBehind;
    private PendingRename? pendingRename;

    /// <summary>Parses a whole captured output at once; used by tests and by callers that already hold the bytes.</summary>
    public static StatusWorkingTree Parse(ReadOnlySpan<byte> output)
    {
        var parser = new StatusParser();
        ReadOnlySpan<byte> rest = output;

        while (!rest.IsEmpty)
        {
            int end = rest.IndexOf(Nul);
            ReadOnlySpan<byte> record = end < 0 ? rest : rest[..end];
            parser.Add(record);
            rest = end < 0 ? default : rest[(end + 1)..];
        }

        return parser.Build();
    }

    public void Add(ReadOnlySpan<byte> record)
    {
        if (pendingRename is { } rename)
        {
            pendingRename = null;
            entries.Add(rename.Complete(GitRecord.Decode(record)));
            return;
        }

        if (record.IsEmpty)
        {
            return;
        }

        if (record[0] is OrdinaryRecord or RenamedRecord or UnmergedRecord && record.Length <= SubmoduleOffset)
        {
            throw new FormatException($"A status record is too short: '{GitRecord.Decode(record)}'.");
        }

        switch (record[0])
        {
            case HeaderMarker:
                AddHeader(record);
                break;
            case OrdinaryRecord:
                entries.Add(ParseOrdinary(record));
                break;
            case RenamedRecord:
                pendingRename = ParseRenamed(record);
                break;
            case UnmergedRecord:
                entries.Add(ParseUnmerged(record));
                break;
            case UntrackedRecord:
                entries.Add(ParsePlain(record, StatusCode.Untracked, true));
                break;
            case IgnoredRecord:
                entries.Add(ParsePlain(record, StatusCode.Ignored, false));
                break;
        }
    }

    public StatusWorkingTree Build()
    {
        // Git omits branch.ab when the upstream branch is gone.
        var header = new StatusBranchHeader(branch, headId, upstream, ahead, behind) { UpstreamGone = upstream is not null && !sawAheadBehind };
        return new StatusWorkingTree(header, [.. entries]);
    }

    private void AddHeader(ReadOnlySpan<byte> record)
    {
        if (record.StartsWith(OidHeader))
        {
            string value = GitRecord.Decode(record[OidHeader.Length..]);
            headId = value != InitialCommit && GitObjectId.TryParse(value, out GitObjectId id) ? id : GitObjectId.Empty;
        }
        else if (record.StartsWith(HeadHeader))
        {
            string name = GitRecord.Decode(record[HeadHeader.Length..]);
            branch = name == DetachedHead ? null : name;
        }
        else if (record.StartsWith(UpstreamHeader))
        {
            upstream = GitRecord.Decode(record[UpstreamHeader.Length..]);
        }
        else if (record.StartsWith(AheadBehindHeader))
        {
            ParseAheadBehind(GitRecord.Decode(record[AheadBehindHeader.Length..]));
        }
    }

    private void ParseAheadBehind(string text)
    {
        string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length != AheadBehindParts)
        {
            return;
        }

        int.TryParse(parts[0].TrimStart(AheadMarker), out ahead);
        int.TryParse(parts[1].TrimStart(BehindMarker), out behind);
        sawAheadBehind = true;
    }

    private static StatusEntry ParseOrdinary(ReadOnlySpan<byte> record)
    {
        StatusCode index = CodeOf(record[XyOffset]);
        StatusCode worktree = CodeOf(record[XyOffset + 1]);
        string path = GitRecord.Decode(AfterSpaces(record, OrdinaryPathSpaces));
        return new StatusEntry(path, null, index, worktree, StatusConflictKind.None, record[SubmoduleOffset] == SubmoduleMarker, false);
    }

    private static PendingRename ParseRenamed(ReadOnlySpan<byte> record)
    {
        StatusCode index = CodeOf(record[XyOffset]);
        StatusCode worktree = CodeOf(record[XyOffset + 1]);
        string path = GitRecord.Decode(AfterSpaces(record, RenamedPathSpaces));
        return new PendingRename(path, index, worktree, record[SubmoduleOffset] == SubmoduleMarker);
    }

    private static StatusEntry ParseUnmerged(ReadOnlySpan<byte> record)
    {
        StatusConflictKind kind = ConflictOf(record[XyOffset], record[XyOffset + 1]);
        string path = GitRecord.Decode(AfterSpaces(record, UnmergedPathSpaces));
        return new StatusEntry(path, null, StatusCode.Unmerged, StatusCode.Unmerged, kind, record[SubmoduleOffset] == SubmoduleMarker, false);
    }

    private static StatusEntry ParsePlain(ReadOnlySpan<byte> record, StatusCode code, bool untracked)
    {
        string path = GitRecord.Decode(record[PlainPathOffset..]);
        return new StatusEntry(path, null, code, code, StatusConflictKind.None, false, untracked);
    }

    private static ReadOnlySpan<byte> AfterSpaces(ReadOnlySpan<byte> record, int spaces)
    {
        ReadOnlySpan<byte> rest = record;

        for (int i = 0; i < spaces; i++)
        {
            int index = rest.IndexOf(Space);

            if (index < 0)
            {
                return default;
            }

            rest = rest[(index + 1)..];
        }

        return rest;
    }

    private static StatusCode CodeOf(byte letter)
    {
        return (char)letter switch
        {
            'M' => StatusCode.Modified,
            'T' => StatusCode.TypeChanged,
            'A' => StatusCode.Added,
            'D' => StatusCode.Deleted,
            'R' => StatusCode.Renamed,
            'C' => StatusCode.Copied,
            'U' => StatusCode.Unmerged,
            _ => StatusCode.Unmodified,
        };
    }

    private static StatusConflictKind ConflictOf(byte index, byte worktree)
    {
        return ((char)index, (char)worktree) switch
        {
            ('D', 'D') => StatusConflictKind.BothDeleted,
            ('A', 'U') => StatusConflictKind.AddedByUs,
            ('U', 'D') => StatusConflictKind.DeletedByThem,
            ('U', 'A') => StatusConflictKind.AddedByThem,
            ('D', 'U') => StatusConflictKind.DeletedByUs,
            ('A', 'A') => StatusConflictKind.BothAdded,
            _ => StatusConflictKind.BothModified,
        };
    }

    private readonly record struct PendingRename(string Path, StatusCode Index, StatusCode Worktree, bool IsSubmodule)
    {
        public StatusEntry Complete(string originalPath)
        {
            return new StatusEntry(Path, originalPath, Index, Worktree, StatusConflictKind.None, IsSubmodule, false);
        }
    }
}
