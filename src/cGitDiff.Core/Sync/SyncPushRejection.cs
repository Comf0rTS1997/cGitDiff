using System.Diagnostics.CodeAnalysis;
using cGitDiff.Core.Git;

namespace cGitDiff.Core.Sync;

/// <summary>A push git refused, with a plain-language message and the detail lines it was built from, such as the owner of each locked file.</summary>
public sealed record SyncPushRejection(SyncPushRejectionReason Reason, string Message, IReadOnlyList<string> Details)
{
    /// <summary>Classifies a failed push from its stderr; false when the failure is not a recognized rejection.</summary>
    public static bool TryParse(GitError error, [NotNullWhen(true)] out SyncPushRejection? rejection)
    {
        rejection = SyncPushRejectionParser.Parse(error.Stderr);
        return rejection is not null;
    }
}
