using System.Buffers;
using System.Text;

namespace cGitDiff.Core.History;

/// <summary>Turns UTF-8 names into shared string instances without allocating for the ones already seen.</summary>
public sealed class HistoryTextInterner
{
    private const int StackLimit = 256;

    private readonly HashSet<string> table = new(StringComparer.Ordinal);
    private readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> lookup;

    public HistoryTextInterner()
    {
        lookup = table.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    public int Count => table.Count;

    public string Intern(ReadOnlySpan<byte> utf8)
    {
        if (utf8.IsEmpty)
        {
            return string.Empty;
        }

        char[]? rented = null;
        Span<char> buffer = utf8.Length <= StackLimit ? stackalloc char[StackLimit] : (rented = ArrayPool<char>.Shared.Rent(utf8.Length));

        try
        {
            int length = Encoding.UTF8.GetChars(utf8, buffer);
            return InternChars(buffer[..length]);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    private string InternChars(ReadOnlySpan<char> text)
    {
        if (lookup.TryGetValue(text, out string? existing))
        {
            return existing;
        }

        string created = new(text);
        table.Add(created);
        return created;
    }
}
