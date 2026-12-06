namespace cGitDiff.Core.Sync;

/// <summary>Reads git's English push failure output, which the runner forces with LC_ALL=C.</summary>
internal static class SyncPushRejectionParser
{
    private const string LockedFileMarker = "locked file";
    private const string LockOwnerPrefix = "* ";
    private const string NonFastForwardMarker = "(non-fast-forward)";
    private const string FetchFirstMarker = "(fetch first)";
    private const string StaleInfoMarker = "(stale info)";
    private const string RemoteUpdatedMarker = "(remote ref updated since checkout)";
    private const string HookDeclinedMarker = "hook declined";
    private const string RemoteLinePrefix = "remote:";
    private const string RejectedLineMarker = "[remote rejected]";
    private const string NonFastForwardMessage = "The remote branch has commits you do not have. Fetch and integrate them, then push again.";
    private const string StaleLeaseMessage = "The remote branch has commits your branch does not include, so the force push was refused. Integrate them first, then push again.";
    private const string LfsLockedMessage = "Git LFS refused the push because files are locked by someone else";
    private const string HookDeclinedMessage = "The remote declined the push";

    public static SyncPushRejection? Parse(string stderr)
    {
        string[] lines = stderr.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        if (Contains(stderr, LockedFileMarker))
        {
            return LfsLocked(lines);
        }

        if (Contains(stderr, StaleInfoMarker) || Contains(stderr, RemoteUpdatedMarker))
        {
            return new SyncPushRejection(SyncPushRejectionReason.StaleLease, StaleLeaseMessage, []);
        }

        if (Contains(stderr, NonFastForwardMarker) || Contains(stderr, FetchFirstMarker))
        {
            return new SyncPushRejection(SyncPushRejectionReason.NonFastForward, NonFastForwardMessage, []);
        }

        return Contains(stderr, HookDeclinedMarker) ? HookDeclined(lines) : null;
    }

    private static SyncPushRejection LfsLocked(string[] lines)
    {
        string[] owners = lines
            .Where(line => line.StartsWith(LockOwnerPrefix, StringComparison.Ordinal))
            .Select(line => line[LockOwnerPrefix.Length..])
            .ToArray();
        string message = owners.Length == 0 ? LfsLockedMessage + "." : $"{LfsLockedMessage}: {string.Join("; ", owners)}.";
        return new SyncPushRejection(SyncPushRejectionReason.LfsLocked, message, owners);
    }

    private static SyncPushRejection HookDeclined(string[] lines)
    {
        string[] remoteLines = lines
            .Where(line => line.StartsWith(RemoteLinePrefix, StringComparison.Ordinal))
            .Select(line => line[RemoteLinePrefix.Length..].Trim())
            .Where(line => line.Length > 0)
            .ToArray();
        string? rejected = lines.FirstOrDefault(line => line.Contains(RejectedLineMarker, StringComparison.Ordinal));
        string detail = remoteLines.Length > 0 ? string.Join(" ", remoteLines) : rejected ?? HookDeclinedMarker;
        return new SyncPushRejection(SyncPushRejectionReason.HookDeclined, $"{HookDeclinedMessage}: {detail}", remoteLines);
    }

    private static bool Contains(string text, string marker)
    {
        return text.Contains(marker, StringComparison.OrdinalIgnoreCase);
    }
}
