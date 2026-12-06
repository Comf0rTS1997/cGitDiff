using System.Text.RegularExpressions;
using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>Reads the search box: plain text searches messages, "author:" and "path:" narrow by author or file, and hex text may be a commit id.</summary>
public sealed partial record HistorySearch(string? Grep, string? Author, string? Path, string? PickaxeText, string? CommitIdText)
{
    private const string AuthorPrefix = "author:";
    private const string PathPrefix = "path:";
    private const int MinCommitIdLength = 4;

    public static HistorySearch None { get; } = new(null, null, null, null, null);

    public bool IsEmpty => Grep is null && Author is null && Path is null && PickaxeText is null && CommitIdText is null;

    public static HistorySearch Parse(string text, bool pickaxe)
    {
        string trimmed = text.Trim();

        if (trimmed.Length == 0)
        {
            return None;
        }

        if (pickaxe)
        {
            return new HistorySearch(null, null, null, trimmed, null);
        }

        if (trimmed.StartsWith(AuthorPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return ParseAuthor(trimmed[AuthorPrefix.Length..].Trim());
        }

        if (trimmed.StartsWith(PathPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return ParsePath(trimmed[PathPrefix.Length..].Trim());
        }

        string? commitId = trimmed.Length >= MinCommitIdLength && HexText().IsMatch(trimmed) ? trimmed : null;
        return new HistorySearch(trimmed, null, null, null, commitId);
    }

    /// <summary>Applies the search and the author dropdown to a query; the dropdown wins over an author in the text.</summary>
    public HistoryLogQuery Apply(HistoryLogQuery query, string? authorFilter)
    {
        return query with
        {
            Grep = Grep,
            Author = string.IsNullOrEmpty(authorFilter) ? Author : authorFilter,
            Path = Path,
            PickaxeText = PickaxeText,
        };
    }

    private static HistorySearch ParseAuthor(string author)
    {
        return author.Length == 0 ? None : new HistorySearch(null, author, null, null, null);
    }

    private static HistorySearch ParsePath(string path)
    {
        return path.Length == 0 ? None : new HistorySearch(null, null, path, null, null);
    }

    [GeneratedRegex("^[0-9a-fA-F]+$")]
    private static partial Regex HexText();
}
