using System.Text;
using cGitDiff.Core.Git;

namespace cGitDiff.Core.Blame;

/// <summary>Reads `git blame --porcelain --incremental` one line at a time and returns a chunk when its block ends with the filename line.</summary>
public sealed class BlameIncrementalParser
{
    private const byte Space = (byte)' ';
    private const byte LineFeed = (byte)'\n';
    private const int ExpectedHeaderNumbers = 3;

    private static ReadOnlySpan<byte> AuthorKey => "author "u8;

    private static ReadOnlySpan<byte> AuthorMailKey => "author-mail "u8;

    private static ReadOnlySpan<byte> AuthorTimeKey => "author-time "u8;

    private static ReadOnlySpan<byte> SummaryKey => "summary "u8;

    private static ReadOnlySpan<byte> BoundaryKey => "boundary"u8;

    private static ReadOnlySpan<byte> PreviousKey => "previous "u8;

    private static ReadOnlySpan<byte> FilenameKey => "filename "u8;

    private readonly Dictionary<GitObjectId, BlameCommit> commits = new();
    private bool inBlock;
    private GitObjectId blockId;
    private int blockSourceLine;
    private int blockFinalLine;
    private int blockLineCount;
    private bool hasDetails;
    private string authorName = string.Empty;
    private string authorEmail = string.Empty;
    private long authorTime;
    private string summary = string.Empty;
    private bool isBoundary;
    private GitObjectId? previousId;
    private string? previousPath;

    /// <summary>How many distinct commits were seen so far.</summary>
    public int CommitCount => commits.Count;

    /// <summary>Parses a whole captured output; tests and tools use it, the service feeds lines as they stream.</summary>
    public static IReadOnlyList<BlameChunk> ParseAll(ReadOnlySpan<byte> output)
    {
        var parser = new BlameIncrementalParser();
        var chunks = new List<BlameChunk>();
        ReadOnlySpan<byte> rest = output;

        while (!rest.IsEmpty)
        {
            int end = rest.IndexOf(LineFeed);
            ReadOnlySpan<byte> line = end < 0 ? rest : rest[..end];
            rest = end < 0 ? default : rest[(end + 1)..];

            if (parser.PushLine(line) is { } chunk)
            {
                chunks.Add(chunk);
            }
        }

        return chunks;
    }

    /// <summary>Feeds one line without its line feed; returns the finished chunk when the line closed one.</summary>
    public BlameChunk? PushLine(ReadOnlySpan<byte> line)
    {
        if (line.IsEmpty)
        {
            return null;
        }

        if (!inBlock)
        {
            inBlock = TryStartBlock(line);
            return null;
        }

        if (line.StartsWith(FilenameKey))
        {
            return FinishBlock(line[FilenameKey.Length..]);
        }

        ReadDetail(line);
        return null;
    }

    private bool TryStartBlock(ReadOnlySpan<byte> line)
    {
        int firstSpace = line.IndexOf(Space);

        if ((firstSpace != GitObjectId.Sha1HexLength && firstSpace != GitObjectId.Sha256HexLength) || !GitObjectId.TryParse(line[..firstSpace], out blockId))
        {
            return false;
        }

        Span<int> numbers = stackalloc int[ExpectedHeaderNumbers];
        ReadOnlySpan<byte> rest = line[(firstSpace + 1)..];

        for (int i = 0; i < numbers.Length; i++)
        {
            int end = rest.IndexOf(Space);
            ReadOnlySpan<byte> token = end < 0 ? rest : rest[..end];

            if (!int.TryParse(token, out numbers[i]))
            {
                return false;
            }

            rest = end < 0 ? default : rest[(end + 1)..];
        }

        blockSourceLine = numbers[0];
        blockFinalLine = numbers[1];
        blockLineCount = numbers[2];
        ResetDetails();
        return true;
    }

    private void ResetDetails()
    {
        hasDetails = false;
        authorName = string.Empty;
        authorEmail = string.Empty;
        authorTime = 0;
        summary = string.Empty;
        isBoundary = false;
        previousId = null;
        previousPath = null;
    }

    private void ReadDetail(ReadOnlySpan<byte> line)
    {
        if (line.StartsWith(AuthorKey))
        {
            hasDetails = true;
            authorName = Encoding.UTF8.GetString(line[AuthorKey.Length..]);
        }
        else if (line.StartsWith(AuthorMailKey))
        {
            authorEmail = Encoding.UTF8.GetString(line[AuthorMailKey.Length..]).Trim('<', '>');
        }
        else if (line.StartsWith(AuthorTimeKey))
        {
            long.TryParse(line[AuthorTimeKey.Length..], out authorTime);
        }
        else if (line.StartsWith(SummaryKey))
        {
            summary = Encoding.UTF8.GetString(line[SummaryKey.Length..]);
        }
        else if (line.SequenceEqual(BoundaryKey))
        {
            isBoundary = true;
        }
        else if (line.StartsWith(PreviousKey))
        {
            ReadPrevious(line[PreviousKey.Length..]);
        }
    }

    private void ReadPrevious(ReadOnlySpan<byte> value)
    {
        int space = value.IndexOf(Space);

        if (space > 0 && GitObjectId.TryParse(value[..space], out GitObjectId id))
        {
            previousId = id;
            previousPath = BlamePathText.Decode(value[(space + 1)..]);
        }
    }

    private BlameChunk FinishBlock(ReadOnlySpan<byte> pathText)
    {
        inBlock = false;
        BlameCommit commit = ResolveCommit();
        return new BlameChunk(commit, blockSourceLine, blockFinalLine, blockLineCount, BlamePathText.Decode(pathText), previousId, previousPath);
    }

    private BlameCommit ResolveCommit()
    {
        if (hasDetails)
        {
            var created = new BlameCommit(blockId, authorName, authorEmail, authorTime, summary, isBoundary);
            commits[blockId] = created;
            return created;
        }

        if (commits.TryGetValue(blockId, out BlameCommit? known))
        {
            return known;
        }

        // Git always sends the details before a commit's second chunk; a stream that does not is shown with blanks.
        var placeholder = new BlameCommit(blockId, string.Empty, string.Empty, 0, string.Empty, false);
        commits[blockId] = placeholder;
        return placeholder;
    }
}
