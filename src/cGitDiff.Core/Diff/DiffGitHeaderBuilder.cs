using System.Text;

namespace cGitDiff.Core.Diff;

/// <summary>Collects the header lines of one file of a unified diff and turns them into a FileDiff once the hunks are known.</summary>
internal sealed class DiffGitHeaderBuilder
{
    private const string RegularFileTypeBits = "10";
    private const string SymlinkTypeBits = "12";
    private const string GitlinkTypeBits = "16";
    private const int TypeBitsLength = 2;

    private readonly StringBuilder raw = new();
    private readonly List<DiffHunk> hunks = [];
    private readonly string oldPathFromDiffLine;
    private readonly string newPathFromDiffLine;
    private string? oldPathFromSide;
    private string? newPathFromSide;
    private string? oldMode;
    private string? newMode;
    private string? newFileMode;
    private string? deletedFileMode;
    private string? indexMode;
    private string? renameFrom;
    private string? renameTo;
    private string? copyFrom;
    private string? copyTo;
    private bool isBinary;
    private bool hasInvalidEncoding;

    public DiffGitHeaderBuilder(ReadOnlySpan<byte> diffGitRest, string diffGitLine)
    {
        (oldPathFromDiffLine, newPathFromDiffLine) = DiffPathText.ParseDiffGitLine(diffGitRest);
        raw.Append(diffGitLine).Append('\n');
    }

    public bool HasHunks => hunks.Count > 0;

    public void AddHeaderLine(ReadOnlySpan<byte> line)
    {
        raw.Append(DiffText.Decode(line)).Append('\n');

        if (TryValue(line, "old mode "u8, out ReadOnlySpan<byte> value))
        {
            oldMode = DiffText.Decode(value);
        }
        else if (TryValue(line, "new mode "u8, out value))
        {
            newMode = DiffText.Decode(value);
        }
        else if (TryValue(line, "new file mode "u8, out value))
        {
            newFileMode = DiffText.Decode(value);
        }
        else if (TryValue(line, "deleted file mode "u8, out value))
        {
            deletedFileMode = DiffText.Decode(value);
        }
        else
        {
            AddPathLine(line);
        }
    }

    public void AddHunk(DiffHunk hunk, bool invalidEncoding)
    {
        hunks.Add(hunk);
        hasInvalidEncoding |= invalidEncoding;
    }

    public DiffFile Build()
    {
        DiffFileChangeStatus status = ResolveStatus();
        string path = ResolvePath(status);
        string? oldPath = status is DiffFileChangeStatus.Renamed or DiffFileChangeStatus.Copied ? renameFrom ?? copyFrom ?? oldPathFromSide ?? oldPathFromDiffLine : null;
        DiffHunk[] hunkArray = hunks.ToArray();
        DiffEolProbe.Outcome probe = DiffEolProbe.Examine(hunkArray);

        return new DiffFile(
            path,
            oldPath,
            status,
            status == DiffFileChangeStatus.Added ? null : oldMode ?? deletedFileMode ?? indexMode,
            status == DiffFileChangeStatus.Deleted ? null : newMode ?? newFileMode ?? indexMode,
            isBinary,
            probe.IsEolOnly,
            probe.IsEncodingOnly,
            false,
            null,
            null,
            raw.ToString(),
            hunkArray)
        {
            HasInvalidEncoding = hasInvalidEncoding,
        };
    }

    private void AddPathLine(ReadOnlySpan<byte> line)
    {
        if (TryValue(line, "rename from "u8, out ReadOnlySpan<byte> value))
        {
            renameFrom = DiffPathText.ParsePlainPath(value);
        }
        else if (TryValue(line, "rename to "u8, out value))
        {
            renameTo = DiffPathText.ParsePlainPath(value);
        }
        else if (TryValue(line, "copy from "u8, out value))
        {
            copyFrom = DiffPathText.ParsePlainPath(value);
        }
        else if (TryValue(line, "copy to "u8, out value))
        {
            copyTo = DiffPathText.ParsePlainPath(value);
        }
        else if (TryValue(line, "--- "u8, out value))
        {
            oldPathFromSide = DiffPathText.ParseSidePath(value);
        }
        else if (TryValue(line, "+++ "u8, out value))
        {
            newPathFromSide = DiffPathText.ParseSidePath(value);
        }
        else if (TryValue(line, "index "u8, out value))
        {
            indexMode = ParseIndexMode(value);
        }
        else if (line.StartsWith("Binary files "u8) || line.StartsWith("GIT binary patch"u8))
        {
            isBinary = true;
        }
    }

    private DiffFileChangeStatus ResolveStatus()
    {
        if (newFileMode is not null)
        {
            return DiffFileChangeStatus.Added;
        }

        if (deletedFileMode is not null)
        {
            return DiffFileChangeStatus.Deleted;
        }

        if (renameFrom is not null)
        {
            return DiffFileChangeStatus.Renamed;
        }

        if (copyFrom is not null)
        {
            return DiffFileChangeStatus.Copied;
        }

        return IsTypeChange() ? DiffFileChangeStatus.TypeChanged : DiffFileChangeStatus.Modified;
    }

    private bool IsTypeChange()
    {
        if (oldMode is null || newMode is null || oldMode.Length < TypeBitsLength || newMode.Length < TypeBitsLength)
        {
            return false;
        }

        string oldType = oldMode[..TypeBitsLength];
        string newType = newMode[..TypeBitsLength];
        return oldType != newType && IsKnownType(oldType) && IsKnownType(newType);
    }

    private static bool IsKnownType(string typeBits)
    {
        return typeBits is RegularFileTypeBits or SymlinkTypeBits or GitlinkTypeBits;
    }

    private string ResolvePath(DiffFileChangeStatus status)
    {
        if (status == DiffFileChangeStatus.Deleted)
        {
            return oldPathFromSide ?? oldPathFromDiffLine;
        }

        string fromDiffLine = newPathFromDiffLine.Length > 0 ? newPathFromDiffLine : oldPathFromDiffLine;
        return renameTo ?? copyTo ?? newPathFromSide ?? oldPathFromSide ?? fromDiffLine;
    }

    private static string? ParseIndexMode(ReadOnlySpan<byte> value)
    {
        int space = value.IndexOf((byte)' ');
        return space < 0 ? null : DiffText.Decode(value[(space + 1)..]);
    }

    private static bool TryValue(ReadOnlySpan<byte> line, ReadOnlySpan<byte> prefix, out ReadOnlySpan<byte> value)
    {
        if (line.StartsWith(prefix))
        {
            value = line[prefix.Length..];
            return true;
        }

        value = default;
        return false;
    }
}
