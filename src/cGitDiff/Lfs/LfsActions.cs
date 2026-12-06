using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Lfs;

/// <summary>Every LFS action a user can start from a file menu, the palette or the repository settings; one per window.</summary>
public sealed class LfsActions
{
    private const string CancelText = "Cancel";
    private const string PathPromptTitle = "File path";
    private const string PathPromptLabel = "Path of the file, relative to the repository";
    private const string PathRequired = "Enter the path of a file.";
    private const string PatternPromptTitle = "Track a pattern with Git LFS";
    private const string PatternPromptLabel = "Pattern, for example *.psd or assets/**/*.bin";
    private const string PatternRequired = "Enter a pattern.";
    private const string TrackText = "Track";
    private const string UntrackTitle = "Untrack a pattern from Git LFS";
    private const string UntrackText = "Untrack";
    private const string LockText = "Lock";
    private const string UnlockText = "Unlock";
    private const string ForceUnlockText = "Force unlock";
    private const char Slash = '/';

    private readonly IWorkspace workspace;
    private readonly ILfsService lfs;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly IToastService toasts;

    public LfsActions(IWorkspace workspace, ILfsService lfs, IOperationRunner runner, IDialogService dialogs, IToastService toasts)
    {
        this.workspace = workspace;
        this.lfs = lfs;
        this.runner = runner;
        this.dialogs = dialogs;
        this.toasts = toasts;
    }

    public bool HasRepository => workspace.Repo is not null;

    public async Task LockAsync(RepoContext repo, IReadOnlyList<string> paths)
    {
        var result = await runner.RunWriteAsync(
            "Lock with Git LFS",
            false,
            async cancellationToken =>
            {
                foreach (var path in paths)
                {
                    await lfs.LockAsync(repo, path, cancellationToken);
                }
            });

        if (result.IsSuccess)
        {
            toasts.Success($"Locked {Describe(paths)}.");
        }
    }

    public async Task UnlockAsync(RepoContext repo, IReadOnlyList<string> paths)
    {
        var result = await runner.RunWriteAsync(
            "Unlock with Git LFS",
            false,
            async cancellationToken =>
            {
                foreach (var path in paths)
                {
                    await lfs.UnlockAsync(repo, path, false, cancellationToken);
                }
            });

        if (result.IsSuccess)
        {
            toasts.Success($"Unlocked {Describe(paths)}.");
        }
    }

    public async Task ForceUnlockAsync(RepoContext repo, IReadOnlyList<LfsLockTarget> locks)
    {
        var request = new DangerDialogRequest(ForceUnlockText, ForceUnlockConsequence(locks), ForceUnlockText, CancelText)
        {
            Items = [.. locks.Select(held => $"{held.Path} ({held.Owner})")],
        };

        if (!await dialogs.ConfirmDangerAsync(request))
        {
            return;
        }

        var result = await runner.RunWriteAsync(
            "Force unlock with Git LFS",
            false,
            async cancellationToken =>
            {
                foreach (var held in locks)
                {
                    await lfs.UnlockAsync(repo, held.Path, true, cancellationToken);
                }
            });

        if (result.IsSuccess)
        {
            toasts.Success($"Force unlocked {Describe([.. locks.Select(held => held.Path)])}.");
        }
    }

    public async Task TrackAsync(RepoContext repo, string pattern)
    {
        var result = await runner.RunWriteAsync($"Track {pattern} with Git LFS", false, cancellationToken => lfs.TrackAsync(repo, pattern, cancellationToken));

        if (result.IsSuccess)
        {
            toasts.Success($"Git LFS now tracks {pattern}. Commit .gitattributes to share it.");
        }
    }

    public async Task UntrackAsync(RepoContext repo, LfsPattern pattern)
    {
        var result = await runner.RunWriteAsync($"Untrack {pattern.Pattern} from Git LFS", false, cancellationToken => lfs.UntrackAsync(repo, pattern, cancellationToken));

        if (result.IsSuccess)
        {
            toasts.Success($"Git LFS no longer tracks {pattern.Pattern}. Commit {pattern.Source} to share it.");
        }
    }

    public async Task<bool> TrackPromptedAsync(RepoContext repo)
    {
        var pattern = await dialogs.PromptTextAsync(new PromptDialogRequest(PatternPromptTitle, PatternPromptLabel, string.Empty, TrackText, RequireText(PatternRequired)));

        if (pattern is null)
        {
            return false;
        }

        await TrackAsync(repo, pattern.Trim());
        return true;
    }

    public async Task LockPromptedAsync()
    {
        if (workspace.Repo is { } repo && await PromptPathAsync(LockText) is { } path)
        {
            await LockAsync(repo, [path]);
        }
    }

    public async Task UnlockPromptedAsync()
    {
        if (workspace.Repo is not { } repo || await PromptPathAsync(UnlockText) is not { } path)
        {
            return;
        }

        var held = lfs.PeekLocks(repo)?.Find(path);

        if (held is { IsMine: false })
        {
            await ForceUnlockAsync(repo, [new LfsLockTarget(held.Path, held.Owner)]);
            return;
        }

        await UnlockAsync(repo, [path]);
    }

    public async Task UntrackPromptedAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var read = await runner.RunReadAsync("Read the tracked patterns", cancellationToken => lfs.GetPatternsAsync(repo, cancellationToken));

        if (!read.IsSuccess)
        {
            return;
        }

        if (read.Value!.Count == 0)
        {
            toasts.Info("No pattern is tracked with Git LFS in this repository.");
            return;
        }

        var choices = read.Value.Select(pattern => new DialogChoice(pattern.Pattern, pattern.Source)).ToList();
        var picked = await dialogs.ChooseAsync(new ChoiceDialogRequest(UntrackTitle, null, choices, 0, UntrackText));

        if (picked is { } index)
        {
            await UntrackAsync(repo, read.Value[index]);
        }
    }

    public async Task TrackPatternPromptedAsync()
    {
        if (workspace.Repo is { } repo)
        {
            await TrackPromptedAsync(repo);
        }
    }

    private async Task<string?> PromptPathAsync(string confirmText)
    {
        var path = await dialogs.PromptTextAsync(new PromptDialogRequest(PathPromptTitle, PathPromptLabel, string.Empty, confirmText, RequireText(PathRequired)));
        return path?.Trim().Replace('\\', Slash);
    }

    private static Func<string, string?> RequireText(string message)
    {
        return text => string.IsNullOrWhiteSpace(text) ? message : null;
    }

    private static string ForceUnlockConsequence(IReadOnlyList<LfsLockTarget> locks)
    {
        var owners = string.Join(", ", locks.Select(held => held.Owner).Distinct(StringComparer.OrdinalIgnoreCase));
        return $"This removes the lock of {owners}. They may still be editing the file, and their changes can then clash with yours.";
    }

    private static string Describe(IReadOnlyList<string> paths)
    {
        return paths.Count == 1 ? paths[0] : $"{paths.Count} files";
    }
}

/// <summary>A lock someone else holds, named by its path and owner for a force unlock.</summary>
public sealed record LfsLockTarget(string Path, string Owner);
