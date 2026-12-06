namespace cGitDiff.Core.RepoSettings;

/// <summary>Parses "config -z --get-regexp" output: key, a line feed and the value, ended by a NUL.</summary>
internal static class RepoSettingsRemoteConfigParser
{
    public const string RemoteListPattern = @"^remote\..+\.(url|pushurl|fetch)$";
    public const string BranchRemotePattern = @"^branch\..+\.remote$";

    private const string RemotePrefix = "remote.";
    private const string BranchPrefix = "branch.";
    private const string UrlSuffix = ".url";
    private const string PushUrlSuffix = ".pushurl";
    private const string FetchSuffix = ".fetch";
    private const string BranchRemoteSuffix = ".remote";
    private const char KeyValueSeparator = '\n';
    private const char EntrySeparator = '\0';

    public static IReadOnlyList<RepoSettingsRemoteInfo> ParseRemotes(string stdout, IReadOnlyDictionary<string, int> branchCounts)
    {
        var urls = new Dictionary<string, string>(StringComparer.Ordinal);
        var pushUrls = new Dictionary<string, string>(StringComparer.Ordinal);
        var names = new SortedSet<string>(StringComparer.Ordinal);

        foreach ((string key, string value) in Entries(stdout))
        {
            if (!key.StartsWith(RemotePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            string? name = NameOf(key, UrlSuffix, urls, value) ?? NameOf(key, PushUrlSuffix, pushUrls, value) ?? NameOf(key, FetchSuffix, null, value);

            if (name is not null)
            {
                names.Add(name);
            }
        }

        return [.. names.Select(name => new RepoSettingsRemoteInfo(name, urls.GetValueOrDefault(name), pushUrls.GetValueOrDefault(name), branchCounts.GetValueOrDefault(name)))];
    }

    public static IReadOnlyList<string> ParseBranchesOfRemote(string stdout, string remote)
    {
        var branches = new List<string>();

        foreach ((string key, string value) in Entries(stdout))
        {
            bool isBranchKey = key.StartsWith(BranchPrefix, StringComparison.Ordinal) && key.EndsWith(BranchRemoteSuffix, StringComparison.Ordinal);

            if (isBranchKey && string.Equals(value, remote, StringComparison.Ordinal))
            {
                branches.Add(key[BranchPrefix.Length..^BranchRemoteSuffix.Length]);
            }
        }

        branches.Sort(StringComparer.Ordinal);
        return branches;
    }

    private static string? NameOf(string key, string suffix, Dictionary<string, string>? values, string value)
    {
        if (!key.EndsWith(suffix, StringComparison.Ordinal))
        {
            return null;
        }

        string name = key[RemotePrefix.Length..^suffix.Length];

        if (values is not null)
        {
            values[name] = value;
        }

        return name;
    }

    private static IEnumerable<(string Key, string Value)> Entries(string stdout)
    {
        foreach (string entry in stdout.Split(EntrySeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            int split = entry.IndexOf(KeyValueSeparator);

            if (split > 0)
            {
                yield return (entry[..split], entry[(split + 1)..]);
            }
        }
    }
}
