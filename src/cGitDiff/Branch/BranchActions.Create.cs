using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Picker;
using cGitDiff.Toasts;

namespace cGitDiff.Branch;

public sealed partial class BranchActions
{
    private const string NewBranchTitle = "New branch";
    private const string NewBranchConfirm = "Create";
    private const string RenameLabel = "New name";
    private const string RenameConfirm = "Rename";
    private const string SameNameProblem = "Enter a different name.";
    private const int StartShortIdLength = 7;

    /// <summary>Asks for a name and a start point, then creates the branch without tracking unless the user asked.</summary>
    public async Task NewBranchAsync(string? startPoint)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var refs = refCache.Latest;
        var existing = refs?.Branches.Select(branch => branch.Name).ToList() ?? [];
        var remotes = refs?.RemoteBranches.Select(remote => remote.Name).ToList() ?? [];
        var start = startPoint ?? HeadRevision;
        var dialog = new BranchCreateDialogViewModel(existing, remotes, start)
        {
            StartSummary = await ReadStartSummaryAsync(repo, start),
        };
        if (!await dialogs.ShowCustomAsync(new CustomDialogRequest(NewBranchTitle, dialog, NewBranchConfirm, CancelText)))
        {
            return;
        }

        var request = dialog.ToRequest();
        var result = await runner.RunWriteAsync(
            $"Create branch {request.Name}",
            request.Checkout,
            token => branches.CreateAsync(repo, request.Name, request.StartPoint, request.TrackMode, request.Checkout, token));
        if (result.IsSuccess)
        {
            toasts.Success(request.Checkout ? $"Created {request.Name} and switched to it." : $"Created {request.Name}.");
        }
    }

    private async Task<PickerCommitSummary?> ReadStartSummaryAsync(RepoContext repo, string start)
    {
        var result = await runner.RunReadAsync("Read commit", token => log.GetHeaderAsync(repo, start, token));
        if (!result.IsSuccess || result.Value is not { } header)
        {
            return null;
        }

        return new PickerCommitSummary(header.Id.ToShortString(StartShortIdLength), header.Subject, start == HeadRevision);
    }

    public async Task RenameAsync(string name)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var existing = refCache.Latest?.Branches.Select(branch => branch.Name).ToList() ?? [];
        var prompt = new PromptDialogRequest($"Rename {name}", RenameLabel, name, RenameConfirm, text => text == name ? SameNameProblem : BranchNameRules.Validate(text, existing));
        var newName = await dialogs.PromptTextAsync(prompt);
        if (newName is null)
        {
            return;
        }

        var result = await runner.RunWriteAsync($"Rename {name}", false, token => branches.RenameAsync(repo, name, newName, token));
        if (result.IsSuccess)
        {
            toasts.Success($"Renamed {name} to {newName}.");
        }
    }
}
