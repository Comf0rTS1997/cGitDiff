namespace cGitDiff.Core.RepoSettings;

/// <summary>Finds the remote-tracking branches whose source branch is gone, by mapping them back through the remote's fetch refspecs.</summary>
internal static class RepoSettingsRemoteStaleBranches
{
    public const string TrackingPrefix = "refs/remotes/";

    private const string DefaultSpecFormat = "+refs/heads/*:refs/remotes/{0}/*";
    private const string HeadSuffix = "/HEAD";
    private const string RefPrefix = "refs/";
    private const string HeadsPrefix = "refs/heads/";
    private const string TagsPrefix = "refs/tags/";
    private const char Glob = '*';
    private const char Force = '+';
    private const char Negative = '^';
    private const char SpecSeparator = ':';

    /// <summary>Returns the stale tracking refs as short names such as origin/gone; remoteRefs are the full ref names the server lists.</summary>
    public static IReadOnlyList<string> Find(string remote, IReadOnlyList<string> fetchSpecs, IReadOnlyList<string> trackingRefs, IReadOnlySet<string> remoteRefs)
    {
        IReadOnlyList<RefSpec> specs = ParseSpecs(fetchSpecs.Count == 0 ? [string.Format(DefaultSpecFormat, remote)] : fetchSpecs);
        var stale = new List<string>();

        foreach (string tracking in trackingRefs)
        {
            if (tracking.EndsWith(HeadSuffix, StringComparison.Ordinal))
            {
                continue;
            }

            string? source = SourceOf(specs, tracking);

            if (source is not null && !ExistsOnRemote(source, remoteRefs))
            {
                stale.Add(tracking[TrackingPrefix.Length..]);
            }
        }

        stale.Sort(StringComparer.Ordinal);
        return stale;
    }

    private static IReadOnlyList<RefSpec> ParseSpecs(IReadOnlyList<string> lines)
    {
        var specs = new List<RefSpec>();

        foreach (string raw in lines)
        {
            string line = raw.Trim().TrimStart(Force);
            int split = line.IndexOf(SpecSeparator);

            if (line.Length == 0 || line[0] == Negative || split <= 0 || split == line.Length - 1)
            {
                continue;
            }

            specs.Add(new RefSpec(line[..split], line[(split + 1)..]));
        }

        return specs;
    }

    private static string? SourceOf(IReadOnlyList<RefSpec> specs, string tracking)
    {
        foreach (RefSpec spec in specs)
        {
            string? source = spec.SourceFor(tracking);

            if (source is not null)
            {
                return source;
            }
        }

        return null;
    }

    private static bool ExistsOnRemote(string source, IReadOnlySet<string> remoteRefs)
    {
        if (source.StartsWith(RefPrefix, StringComparison.Ordinal))
        {
            return remoteRefs.Contains(source);
        }

        return remoteRefs.Contains(HeadsPrefix + source) || remoteRefs.Contains(TagsPrefix + source) || remoteRefs.Contains(RefPrefix + source);
    }

    private sealed record RefSpec(string Source, string Destination)
    {
        public string? SourceFor(string tracking)
        {
            int destinationGlob = Destination.IndexOf(Glob);
            int sourceGlob = Source.IndexOf(Glob);

            if (destinationGlob < 0 || sourceGlob < 0)
            {
                return destinationGlob < 0 && sourceGlob < 0 && string.Equals(Destination, tracking, StringComparison.Ordinal) ? Source : null;
            }

            string prefix = Destination[..destinationGlob];
            string suffix = Destination[(destinationGlob + 1)..];
            bool matches = tracking.Length >= prefix.Length + suffix.Length
                && tracking.StartsWith(prefix, StringComparison.Ordinal)
                && tracking.EndsWith(suffix, StringComparison.Ordinal);

            if (!matches)
            {
                return null;
            }

            string captured = tracking[prefix.Length..^suffix.Length];
            return Source[..sourceGlob] + captured + Source[(sourceGlob + 1)..];
        }
    }
}
