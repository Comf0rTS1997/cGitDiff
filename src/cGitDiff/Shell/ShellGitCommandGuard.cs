using cGitDiff.Safety;

namespace cGitDiff.Shell;

/// <summary>What a command typed into the git log box would do that design section 7 asks about, read from its arguments alone.</summary>
public sealed record ShellGitRisk(string Subcommand, SafetyAction? Destructive, string? ProtectedAction, string? Rejection, bool Mutates, IReadOnlyList<string> PushTargets)
{
    public static ShellGitRisk Harmless(string subcommand) => new(subcommand, null, null, null, false, []);
}

/// <summary>Sorts a typed git command into destructive, protected-branch, refused or harmless, so the box obeys the same safety model as the buttons.</summary>
public static class ShellGitCommandGuard
{
    private const string PlainForceRefusal = "A plain force push is not offered. Use --force-with-lease, which refuses when someone else pushed in the meantime.";
    private const string RefspecForcePrefix = "+";
    private const string RefspecDeletePrefix = ":";
    private const string HeadsPrefix = "refs/heads/";
    private const string OptionPrefix = "-";
    private const string LongOptionPrefix = "--";
    private const string EndOfOptions = "--";

    private static readonly string[] ValueTakingGlobalOptions = ["-c", "-C", "--git-dir", "--work-tree", "--namespace", "--super-prefix", "--config-env", "--exec-path"];

    private static readonly string[] MutatingCommands =
    [
        "add", "am", "apply", "cherry-pick", "clean", "commit", "merge", "mv", "pull", "push", "rebase", "reset", "restore", "revert", "rm", "switch", "checkout",
    ];

    private static readonly string[] BranchMutatingOptions = ["-d", "-D", "-m", "-M", "-c", "-C", "-u", "--delete", "--move", "--copy", "--set-upstream-to", "--unset-upstream", "--edit-description"];

    private static readonly string[] TagMutatingOptions = ["-a", "-s", "-d", "-f", "-m", "-F", "-u", "--annotate", "--sign", "--delete", "--force", "--message", "--file"];

    private static readonly string[] StashReadOnly = ["list", "show"];

    private static readonly string[] StashDropping = ["drop", "clear"];

    /// <summary>The risk of a command whose first word is the argument list's first item, without a leading "git".</summary>
    public static ShellGitRisk Assess(IReadOnlyList<string> args)
    {
        var index = SubcommandIndex(args);
        if (index < 0)
        {
            return ShellGitRisk.Harmless(string.Empty);
        }

        var subcommand = args[index];
        var rest = args.Skip(index + 1).ToList();
        return subcommand switch
        {
            "reset" => AssessReset(rest),
            "commit" => new ShellGitRisk(subcommand, null, "commit", null, true, []),
            "clean" => AssessClean(rest),
            "push" => AssessPush(rest),
            "branch" => AssessBranch(rest),
            "stash" => AssessStash(rest),
            "checkout" => AssessCheckout(rest),
            "switch" => AssessSwitch(rest),
            "restore" => AssessRestore(rest),
            "tag" => new ShellGitRisk(subcommand, null, null, null, ChangesRefs(rest, TagMutatingOptions), []),
            "worktree" => new ShellGitRisk(subcommand, null, null, null, !string.Equals(rest.FirstOrDefault(), "list", StringComparison.Ordinal), []),
            _ => new ShellGitRisk(subcommand, null, null, null, MutatingCommands.Contains(subcommand), []),
        };
    }

    private static int SubcommandIndex(IReadOnlyList<string> args)
    {
        for (var index = 0; index < args.Count; index++)
        {
            var arg = args[index];
            if (ValueTakingGlobalOptions.Contains(arg, StringComparer.Ordinal))
            {
                index++;
                continue;
            }

            if (!arg.StartsWith(OptionPrefix, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    private static ShellGitRisk AssessReset(List<string> rest)
    {
        var hard = HasLong(rest, "--hard");
        return new ShellGitRisk("reset", hard ? SafetyAction.HardReset : null, "reset", null, true, []);
    }

    private static ShellGitRisk AssessClean(List<string> rest)
    {
        var dryRun = HasLong(rest, "--dry-run") || HasShort(rest, 'n');
        return new ShellGitRisk("clean", dryRun ? null : SafetyAction.Clean, null, null, !dryRun, []);
    }

    private static ShellGitRisk AssessPush(List<string> rest)
    {
        var positionals = rest.Where(arg => !arg.StartsWith(OptionPrefix, StringComparison.Ordinal)).ToList();
        var refspecs = positionals.Skip(1).ToList();
        var targets = refspecs.Select(Destination).Where(name => name.Length > 0).ToList();
        var plainForce = HasLong(rest, "--force") || HasShort(rest, 'f') || refspecs.Any(refspec => refspec.StartsWith(RefspecForcePrefix, StringComparison.Ordinal));
        if (plainForce)
        {
            return new ShellGitRisk("push", null, null, PlainForceRefusal, true, targets);
        }

        var lease = rest.Any(arg => arg.StartsWith("--force-with-lease", StringComparison.Ordinal) || arg.StartsWith("--force-if-includes", StringComparison.Ordinal));
        var deleting = HasLong(rest, "--delete") || HasShort(rest, 'd') || refspecs.Any(refspec => refspec.StartsWith(RefspecDeletePrefix, StringComparison.Ordinal));
        SafetyAction? destructive = lease ? SafetyAction.ForcePush : deleting ? SafetyAction.DeleteBranch : null;
        return new ShellGitRisk("push", destructive, lease ? "force push" : null, null, true, targets);
    }

    private static string Destination(string refspec)
    {
        var name = refspec.TrimStart(RefspecForcePrefix[0]);
        var colon = name.IndexOf(':');
        name = colon >= 0 ? name[(colon + 1)..] : name;
        return name.StartsWith(HeadsPrefix, StringComparison.Ordinal) ? name[HeadsPrefix.Length..] : name;
    }

    private static ShellGitRisk AssessBranch(List<string> rest)
    {
        var force = HasLong(rest, "--force") || HasShort(rest, 'f');
        var forcedDelete = HasShort(rest, 'D') || ((HasShort(rest, 'd') || HasLong(rest, "--delete")) && force);
        return new ShellGitRisk("branch", forcedDelete ? SafetyAction.DeleteBranch : null, null, null, ChangesRefs(rest, BranchMutatingOptions), []);
    }

    private static ShellGitRisk AssessStash(List<string> rest)
    {
        var verb = rest.FirstOrDefault(arg => !arg.StartsWith(OptionPrefix, StringComparison.Ordinal));
        var readOnly = verb is not null && StashReadOnly.Contains(verb, StringComparer.Ordinal);
        var dropping = verb is not null && StashDropping.Contains(verb, StringComparer.Ordinal);
        return new ShellGitRisk("stash", dropping ? SafetyAction.DropStash : null, null, null, !readOnly, []);
    }

    private static ShellGitRisk AssessCheckout(List<string> rest)
    {
        var discards = HasLong(rest, "--force") || HasShort(rest, 'f') || HasLong(rest, "--discard-changes") || HasPathsSeparator(rest) || rest.Contains(".");
        return new ShellGitRisk("checkout", discards ? SafetyAction.Discard : null, null, null, true, []);
    }

    private static ShellGitRisk AssessSwitch(List<string> rest)
    {
        var discards = HasLong(rest, "--discard-changes") || HasLong(rest, "--force") || HasShort(rest, 'f');
        return new ShellGitRisk("switch", discards ? SafetyAction.Discard : null, null, null, true, []);
    }

    private static ShellGitRisk AssessRestore(List<string> rest)
    {
        var stagedOnly = HasLong(rest, "--staged") && !HasLong(rest, "--worktree") && !HasShort(rest, 'W');
        return new ShellGitRisk("restore", stagedOnly ? null : SafetyAction.Discard, null, null, true, []);
    }

    // A branch or tag command only lists when it has no name to create and no changing option, or says --list.
    private static bool ChangesRefs(List<string> rest, string[] changingOptions)
    {
        if (HasLong(rest, "--list") || HasShort(rest, 'l'))
        {
            return false;
        }

        var hasName = rest.Any(arg => !arg.StartsWith(OptionPrefix, StringComparison.Ordinal));
        return hasName || rest.Any(arg => changingOptions.Contains(arg, StringComparer.Ordinal) || arg.StartsWith("--set-upstream-to=", StringComparison.Ordinal));
    }

    private static bool HasPathsSeparator(List<string> rest)
    {
        return rest.Contains(EndOfOptions);
    }

    private static bool HasLong(List<string> args, string option)
    {
        return args.Any(arg => string.Equals(arg, option, StringComparison.Ordinal));
    }

    // Short options may be grouped, as in -fd or -nfd, so the letter is looked for inside every group.
    private static bool HasShort(List<string> args, char letter)
    {
        return args.Any(arg => arg.StartsWith(OptionPrefix, StringComparison.Ordinal) && !arg.StartsWith(LongOptionPrefix, StringComparison.Ordinal) && arg.Contains(letter));
    }
}
