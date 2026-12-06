using cGitDiff.Core.Git;

namespace cGitDiff.Core.Submodule;

/// <summary>Reads .gitmodules (config -z output) and git submodule status lines.</summary>
internal static class SubmoduleParser
{
    public const string GitmodulesPattern = @"^submodule\..+\.(path|url)$";

    private const string Prefix = "submodule.";
    private const string PathSuffix = ".path";
    private const string UrlSuffix = ".url";
    private const char KeyValueSeparator = '\n';
    private const char EntrySeparator = '\0';
    private const char LineFeed = '\n';
    private const char Space = ' ';
    private const int FlagLength = 1;
    private const char NotInitializedFlag = '-';
    private const char ModifiedFlag = '+';
    private const char ConflictFlag = 'U';
    private const string DescribeOpen = " (";

    public static IReadOnlyList<SubmoduleDeclaration> ParseDeclarations(string stdout)
    {
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        var urls = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (string entry in stdout.Split(EntrySeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            int split = entry.IndexOf(KeyValueSeparator);

            if (split <= 0 || !entry.StartsWith(Prefix, StringComparison.Ordinal))
            {
                continue;
            }

            string key = entry[..split];
            string value = entry[(split + 1)..];
            AddByName(key, PathSuffix, value, paths);
            AddByName(key, UrlSuffix, value, urls);
        }

        return [.. paths.Select(pair => new SubmoduleDeclaration(pair.Key, pair.Value, urls.GetValueOrDefault(pair.Key))).OrderBy(declaration => declaration.Path, StringComparer.Ordinal)];
    }

    public static IReadOnlyList<SubmoduleInfo> ParseStatus(string stdout, IReadOnlyList<SubmoduleDeclaration> declarations)
    {
        var submodules = new List<SubmoduleInfo>();

        foreach (string line in stdout.Split(LineFeed, StringSplitOptions.RemoveEmptyEntries))
        {
            SubmoduleInfo? parsed = ParseStatusLine(line.TrimEnd('\r'), declarations);

            if (parsed is not null)
            {
                submodules.Add(parsed);
            }
        }

        return submodules;
    }

    private static SubmoduleInfo? ParseStatusLine(string line, IReadOnlyList<SubmoduleDeclaration> declarations)
    {
        int shaEnd = line.IndexOf(Space, FlagLength);

        if (line.Length <= FlagLength || shaEnd < 0 || !GitObjectId.TryParse(line.AsSpan(FlagLength, shaEnd - FlagLength), out GitObjectId id))
        {
            return null;
        }

        string rest = line[(shaEnd + 1)..];
        SubmoduleDeclaration? declared = declarations
            .Where(declaration => rest == declaration.Path || rest.StartsWith(declaration.Path + DescribeOpen, StringComparison.Ordinal))
            .MaxBy(declaration => declaration.Path.Length);
        string path = declared?.Path ?? PathOfUndeclared(rest);
        return new SubmoduleInfo(declared?.Name ?? path, path, declared?.Url, id, StateOf(line[0]));
    }

    private static string PathOfUndeclared(string rest)
    {
        int describe = rest.IndexOf(DescribeOpen, StringComparison.Ordinal);
        return describe < 0 ? rest : rest[..describe];
    }

    private static SubmoduleState StateOf(char flag)
    {
        return flag switch
        {
            NotInitializedFlag => SubmoduleState.NotInitialized,
            ModifiedFlag => SubmoduleState.ModifiedCommit,
            ConflictFlag => SubmoduleState.Conflicted,
            _ => SubmoduleState.UpToDate,
        };
    }

    private static void AddByName(string key, string suffix, string value, Dictionary<string, string> target)
    {
        if (key.EndsWith(suffix, StringComparison.Ordinal))
        {
            target[key[Prefix.Length..^suffix.Length]] = value;
        }
    }
}

/// <summary>A submodule as .gitmodules declares it.</summary>
internal sealed record SubmoduleDeclaration(string Name, string Path, string? Url);
