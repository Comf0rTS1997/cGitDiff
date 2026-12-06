using System.Text;

namespace cGitDiff.Core.Diff;

/// <summary>Builds patches for `git apply`: a whole file, one hunk, or only the selected lines of a hunk.</summary>
public static class DiffPatchBuilder
{
    private const char ContextPrefix = ' ';
    private const char AddedPrefix = '+';
    private const char RemovedPrefix = '-';
    private const string DefaultFileMode = "100644";
    private const string NullDevice = "/dev/null";
    private const string OldPrefix = "a/";
    private const string NewPrefix = "b/";

    private sealed class HunkBody
    {
        private readonly StringBuilder text = new();

        public int ContextCount { get; private set; }

        public int RemovedCount { get; private set; }

        public int AddedCount { get; private set; }

        public string Text => text.ToString();

        public void Add(char prefix, string content)
        {
            text.Append(prefix).Append(content).Append('\n');

            switch (prefix)
            {
                case ContextPrefix:
                    ContextCount++;
                    break;
                case RemovedPrefix:
                    RemovedCount++;
                    break;
                default:
                    AddedCount++;
                    break;
            }
        }

        public void AddMarker(string content)
        {
            text.Append(content).Append('\n');
        }
    }

    /// <summary>The patch of a whole file as git printed it, for Copy patch and Save patch.</summary>
    public static string BuildFilePatch(DiffFile file)
    {
        var patch = new StringBuilder(file.RawHeader);

        foreach (DiffHunk hunk in file.Hunks)
        {
            patch.Append(FormatHunk(hunk, hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount, BodyOfAll(hunk).Text));
        }

        return patch.ToString();
    }

    /// <summary>The patch of one whole hunk; reverse is for a patch that will be applied with `-R`, such as discard and unstage.</summary>
    public static string BuildHunkPatch(DiffFile file, int hunkIndex, bool reverse)
    {
        DiffHunk hunk = RequireHunk(file, hunkIndex);
        return BuildLinePatch(file, hunkIndex, AllChangedLines(hunk), reverse);
    }

    /// <summary>The patch of the selected change lines of a hunk, where the indexes point into the hunk's lines; the other changes stay out of the patch.</summary>
    public static string BuildLinePatch(DiffFile file, int hunkIndex, IReadOnlySet<int> selectedLines, bool reverse)
    {
        DiffHunk hunk = RequireHunk(file, hunkIndex);
        HunkBody body = SelectLines(hunk, selectedLines, reverse);

        if (body.RemovedCount + body.AddedCount == 0)
        {
            throw new InvalidOperationException("No change line is selected, so there is nothing to apply.");
        }

        bool hasContext = body.ContextCount > 0;
        string header = BuildHeader(file, hasContext);
        int oldCount = body.ContextCount + body.RemovedCount;
        int newCount = body.ContextCount + body.AddedCount;
        (int oldStart, int newStart) = reverse ? StartsForReverse(hunk, oldCount, newCount) : StartsForForward(hunk, oldCount, newCount);
        return header + FormatHunk(hunk, oldStart, oldCount, newStart, newCount, body.Text);
    }

    private static DiffHunk RequireHunk(DiffFile file, int hunkIndex)
    {
        if (file.IsBinary || file.HasInvalidEncoding)
        {
            throw new InvalidOperationException("A binary file or a file with invalid UTF-8 cannot be patched by hunk or line.");
        }

        if (hunkIndex < 0 || hunkIndex >= file.Hunks.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(hunkIndex));
        }

        return file.Hunks[hunkIndex];
    }

    private static HashSet<int> AllChangedLines(DiffHunk hunk)
    {
        var all = new HashSet<int>();

        for (int i = 0; i < hunk.Lines.Length; i++)
        {
            if (hunk.Lines[i].Kind is DiffLineKind.Added or DiffLineKind.Removed)
            {
                all.Add(i);
            }
        }

        return all;
    }

    private static HunkBody BodyOfAll(DiffHunk hunk)
    {
        var body = new HunkBody();

        foreach (DiffLine line in hunk.Lines)
        {
            AddAsIs(body, line);
        }

        return body;
    }

    private static void AddAsIs(HunkBody body, DiffLine line)
    {
        switch (line.Kind)
        {
            case DiffLineKind.Added:
                body.Add(AddedPrefix, line.Text);
                break;
            case DiffLineKind.Removed:
                body.Add(RemovedPrefix, line.Text);
                break;
            case DiffLineKind.NoNewline:
                body.AddMarker(line.Text);
                break;
            default:
                body.Add(ContextPrefix, line.Text);
                break;
        }
    }

    /// <summary>One line of a patch under construction; Marker is the no-newline note that follows it, and IsConverted tells that a change line became context.</summary>
    private sealed record PatchLine(char Prefix, string Text, int SourceIndex, bool IsConverted)
    {
        public string? Marker { get; set; }
    }

    private static HunkBody SelectLines(DiffHunk hunk, IReadOnlySet<int> selected, bool reverse)
    {
        var effective = new HashSet<int>(selected);
        List<PatchLine> lines = Emit(hunk, effective, reverse);

        // A context line that ends the file cannot have lines after it, so the whole change run of that line goes in.
        while (FindOrphanMarker(lines) is { } orphan && AddChangeRun(hunk, orphan, effective))
        {
            lines = Emit(hunk, effective, reverse);
        }

        DropMarkersThatLaterLinesContradict(lines);
        var body = new HunkBody();

        foreach (PatchLine line in lines)
        {
            body.Add(line.Prefix, line.Text);

            if (line.Marker is not null)
            {
                body.AddMarker(line.Marker);
            }
        }

        return body;
    }

    private static List<PatchLine> Emit(DiffHunk hunk, IReadOnlySet<int> selected, bool reverse)
    {
        var lines = new List<PatchLine>(hunk.Lines.Length);
        PatchLine? previous = null;

        for (int i = 0; i < hunk.Lines.Length; i++)
        {
            DiffLine line = hunk.Lines[i];

            if (line.Kind == DiffLineKind.NoNewline)
            {
                if (previous is not null)
                {
                    previous.Marker = line.Text;
                }

                continue;
            }

            previous = TryMakeLine(line, i, selected.Contains(i), reverse);

            if (previous is not null)
            {
                lines.Add(previous);
            }
        }

        return lines;
    }

    // An unselected change stays as context on the side that keeps it, and is dropped on the other side.
    private static PatchLine? TryMakeLine(DiffLine line, int index, bool isSelected, bool reverse)
    {
        return line.Kind switch
        {
            DiffLineKind.Context => new PatchLine(ContextPrefix, line.Text, index, false),
            DiffLineKind.Added when isSelected => new PatchLine(AddedPrefix, line.Text, index, false),
            DiffLineKind.Removed when isSelected => new PatchLine(RemovedPrefix, line.Text, index, false),
            DiffLineKind.Added when reverse => new PatchLine(ContextPrefix, line.Text, index, true),
            DiffLineKind.Removed when !reverse => new PatchLine(ContextPrefix, line.Text, index, true),
            _ => null,
        };
    }

    // The source line of a change that became context while it carries a no-newline note and other lines follow it.
    private static int? FindOrphanMarker(List<PatchLine> lines)
    {
        for (int i = 0; i < lines.Count - 1; i++)
        {
            if (lines[i].IsConverted && lines[i].Marker is not null)
            {
                return lines[i].SourceIndex;
            }
        }

        return null;
    }

    private static bool AddChangeRun(DiffHunk hunk, int sourceIndex, HashSet<int> effective)
    {
        int first = sourceIndex;
        int last = sourceIndex;

        while (first > 0 && IsChangeOrMarker(hunk.Lines[first - 1]))
        {
            first--;
        }

        while (last < hunk.Lines.Length - 1 && IsChangeOrMarker(hunk.Lines[last + 1]))
        {
            last++;
        }

        int before = effective.Count;

        for (int i = first; i <= last; i++)
        {
            if (hunk.Lines[i].Kind is DiffLineKind.Added or DiffLineKind.Removed)
            {
                effective.Add(i);
            }
        }

        return effective.Count > before;
    }

    private static bool IsChangeOrMarker(DiffLine line)
    {
        return line.Kind is DiffLineKind.Added or DiffLineKind.Removed or DiffLineKind.NoNewline;
    }

    // A note on a changed line says it ends its side of the file, so it goes when a line of that side comes after it in the patch.
    private static void DropMarkersThatLaterLinesContradict(List<PatchLine> lines)
    {
        for (int i = 0; i < lines.Count - 1; i++)
        {
            PatchLine line = lines[i];

            if (line.Marker is null || line.Prefix == ContextPrefix)
            {
                continue;
            }

            bool sideContinues = lines.Skip(i + 1).Any(next => next.Prefix == ContextPrefix || next.Prefix == line.Prefix);

            if (sideContinues)
            {
                line.Marker = null;
            }
        }
    }

    private static (int OldStart, int NewStart) StartsForForward(DiffHunk hunk, int oldCount, int newCount)
    {
        int oldStart = hunk.OldStart;

        if (oldCount == 0)
        {
            return (oldStart, oldStart + 1);
        }

        return (oldStart, newCount == 0 ? oldStart - 1 : oldStart);
    }

    private static (int OldStart, int NewStart) StartsForReverse(DiffHunk hunk, int oldCount, int newCount)
    {
        int newStart = hunk.NewStart;

        if (newCount == 0)
        {
            return (newStart + 1, newStart);
        }

        return (oldCount == 0 ? newStart - 1 : newStart, newStart);
    }

    private static string FormatHunk(DiffHunk hunk, int oldStart, int oldCount, int newStart, int newCount, string bodyText)
    {
        string context = hunk.HeaderText.Length > 0 ? " " + hunk.HeaderText : string.Empty;
        return $"@@ -{oldStart},{oldCount} +{newStart},{newCount} @@{context}\n{bodyText}";
    }

    private static string BuildHeader(DiffFile file, bool hasContext)
    {
        string path = file.Path;
        var header = new StringBuilder();
        header.Append("diff --git ").Append(Quote(OldPrefix + path)).Append(' ').Append(Quote(NewPrefix + path)).Append('\n');
        bool createsFile = file.Status == DiffFileChangeStatus.Added && !hasContext;
        bool deletesFile = file.Status == DiffFileChangeStatus.Deleted && !hasContext;

        if (createsFile)
        {
            header.Append("new file mode ").Append(file.NewMode ?? DefaultFileMode).Append('\n');
        }
        else if (deletesFile)
        {
            header.Append("deleted file mode ").Append(file.OldMode ?? DefaultFileMode).Append('\n');
        }

        header.Append("--- ").Append(createsFile ? NullDevice : SideName(OldPrefix, path)).Append('\n');
        header.Append("+++ ").Append(deletesFile ? NullDevice : SideName(NewPrefix, path)).Append('\n');
        return header.ToString();
    }

    private static string SideName(string prefix, string path)
    {
        string name = Quote(prefix + path);
        return path.Contains(' ') ? name + '\t' : name;
    }

    private static string Quote(string name)
    {
        bool needsQuotes = name.Any(c => c is '"' or '\\' || c < ' ' || c == '\u007f');

        if (!needsQuotes)
        {
            return name;
        }

        var quoted = new StringBuilder("\"");

        foreach (byte value in Encoding.UTF8.GetBytes(name))
        {
            quoted.Append(EscapeByte(value));
        }

        return quoted.Append('"').ToString();
    }

    private static string EscapeByte(byte value)
    {
        return value switch
        {
            (byte)'"' => "\\\"",
            (byte)'\\' => "\\\\",
            (byte)'\t' => "\\t",
            (byte)'\n' => "\\n",
            (byte)'\r' => "\\r",
            < (byte)' ' or >= 0x7f => $"\\{Convert.ToString(value, 8).PadLeft(3, '0')}",
            _ => ((char)value).ToString(),
        };
    }
}
