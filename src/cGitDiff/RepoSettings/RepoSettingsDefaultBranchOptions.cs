using cGitDiff.Core.Repo;

namespace cGitDiff.RepoSettings;

/// <summary>The Default branch box for one refs snapshot: the entries, the one that shows the setting, and the warning for a configured branch that is gone.</summary>
public sealed class RepoSettingsDefaultBranchOptions
{
    private const string NoBranchText = "no branch";

    private const string NoAutoBranchText = "none found";

    private RepoSettingsDefaultBranchOptions(IReadOnlyList<RepoSettingsDefaultBranchOption> items, RepoSettingsDefaultBranchOption selected, string? warning)
    {
        Items = items;
        Selected = selected;
        Warning = warning;
    }

    public IReadOnlyList<RepoSettingsDefaultBranchOption> Items { get; }

    public RepoSettingsDefaultBranchOption Selected { get; }

    /// <summary>The stale-setting hint, or null while the configured branch exists or the setting is Auto.</summary>
    public string? Warning { get; }

    /// <summary>Auto first, then the local branches, then the remote ones that have no local branch of the same name, so each branch shows once.</summary>
    public static RepoSettingsDefaultBranchOptions Create(RepoRefs snapshot)
    {
        var choice = RepoDefaultBranch.ChoiceOf(snapshot);
        var configured = string.IsNullOrWhiteSpace(choice.Configured) ? null : choice.Configured;
        var auto = new RepoSettingsDefaultBranchOption(null, $"Auto ({AutoNameOf(snapshot, choice)})");
        var localNames = snapshot.Branches.Select(branch => branch.Name).Order(StringComparer.Ordinal).ToList();
        var localSet = localNames.ToHashSet(StringComparer.Ordinal);
        var remoteNames = snapshot.RemoteBranches
            .Where(remote => !localSet.Contains(remote.BranchName))
            .Select(remote => remote.Name)
            .Order(StringComparer.Ordinal);

        List<RepoSettingsDefaultBranchOption> items = [auto, .. localNames.Select(name => new RepoSettingsDefaultBranchOption(name, name)), .. remoteNames.Select(name => new RepoSettingsDefaultBranchOption(name, name))];
        var selected = configured is null ? auto : items.FirstOrDefault(item => item.Value == configured) ?? FindResolved(items, choice, snapshot);

        if (selected is null)
        {
            selected = new RepoSettingsDefaultBranchOption(configured, configured!);
            items.Add(selected);
        }

        return new RepoSettingsDefaultBranchOptions(items, selected, choice.IsStale && configured is not null ? StaleText(choice, configured) : null);
    }

    private static string AutoNameOf(RepoRefs snapshot, RepoDefaultBranchChoice choice)
    {
        var full = snapshot.AutoDefaultBranch ?? (choice.IsAuto || choice.IsStale ? choice.Effective : null);
        return full is null ? NoAutoBranchText : RepoDefaultBranch.ShortNameOf(full) ?? NoAutoBranchText;
    }

    private static RepoSettingsDefaultBranchOption? FindResolved(IReadOnlyList<RepoSettingsDefaultBranchOption> items, RepoDefaultBranchChoice choice, RepoRefs snapshot)
    {
        if (choice.IsStale || choice.Effective is null)
        {
            return null;
        }

        var local = snapshot.Branches.Where(branch => branch.FullName == choice.Effective).Select(branch => branch.Name);
        var remote = snapshot.RemoteBranches.Where(branch => branch.FullName == choice.Effective).Select(branch => branch.Name);
        var name = local.Concat(remote).FirstOrDefault();
        return items.FirstOrDefault(item => item.Value == name);
    }

    private static string StaleText(RepoDefaultBranchChoice choice, string configured)
    {
        return $"{configured} (configured branch not found; using {choice.EffectiveName ?? NoBranchText})";
    }
}
