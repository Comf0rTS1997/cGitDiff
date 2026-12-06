using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Tag;
using cGitDiff.Dialogs;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Safety;
using cGitDiff.Toasts;
using Wpf.Ui.Controls;

namespace cGitDiff.History;

/// <summary>Adds Push tag, Delete tag and Delete tag on remote to the menu of a tag pill or tag row.</summary>
public sealed class HistoryTagMenuContributor : IMenuRefContributor
{
    private const string TagGroup = "tag";
    private const int FirstOrder = 0;

    private readonly ITagService tags;
    private readonly IRepoRefService refs;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly IToastService toasts;
    private readonly ISafetyGuard safety;
    private readonly IAppModeGate gate;

    public HistoryTagMenuContributor(ITagService tags, IRepoRefService refs, IOperationRunner runner, IDialogService dialogs, IToastService toasts, ISafetyGuard safety, IAppModeGate gate)
    {
        this.tags = tags;
        this.refs = refs;
        this.runner = runner;
        this.dialogs = dialogs;
        this.toasts = toasts;
        this.safety = safety;
        this.gate = gate;
    }

    public IReadOnlyList<MenuItemModel> GetItems(MenuRefContext context)
    {
        if (context.Kind != MenuRefKind.Tag)
        {
            return [];
        }

        bool enabled = gate.IsNormal;
        string? reason = gate.DisabledReason;

        return
        [
            new MenuItemModel { Header = "Push tag", Icon = SymbolRegular.ArrowUpload24, Group = TagGroup, Order = FirstOrder, Command = new AsyncRelayCommand(() => PushAsync(context)), IsEnabled = enabled, DisabledReason = reason },
            new MenuItemModel { Header = "Delete tag…", Icon = SymbolRegular.Delete24, IsDanger = true, Group = TagGroup, Order = FirstOrder + 1, Command = new AsyncRelayCommand(() => DeleteAsync(context)), IsEnabled = enabled, DisabledReason = reason },
            new MenuItemModel { Header = "Delete tag on remote…", Icon = SymbolRegular.CloudDismiss24, IsDanger = true, Group = TagGroup, Order = FirstOrder + 2, Command = new AsyncRelayCommand(() => DeleteOnRemoteAsync(context)), IsEnabled = enabled, DisabledReason = reason },
        ];
    }

    private async Task PushAsync(MenuRefContext context)
    {
        string? remote = await ChooseRemoteAsync(context, PushChoice(context));

        if (remote is null)
        {
            return;
        }

        var request = new OperationRequest<bool>($"Pushing tag {context.Name}", async (progress, token) => await PushCoreAsync(context, remote, progress, token), RepoChangeFlags.Refs);
        OperationRunResult<bool> result = await runner.RunAsync(request);

        if (result.IsSuccess)
        {
            toasts.Success($"Tag {context.Name} pushed to {remote}");
        }
    }

    private async Task<bool> PushCoreAsync(MenuRefContext context, string remote, IProgress<Core.Git.GitProgress> progress, CancellationToken token)
    {
        await tags.PushAsync(context.Repo, remote, context.Name, progress, token);
        return true;
    }

    private async Task DeleteAsync(MenuRefContext context)
    {
        var question = new DangerDialogRequest(
            $"Delete tag {context.Name}?",
            "The tag is removed from this repository. The commit stays; a copy of the tag on a server stays until it is deleted there.",
            "Delete tag",
            "Cancel");

        if (!await dialogs.ConfirmDangerAsync(question))
        {
            return;
        }

        var request = new OperationRequest<bool>($"Deleting tag {context.Name}", async (_, token) => await DeleteCoreAsync(context, token), RepoChangeFlags.Refs);
        OperationRunResult<bool> result = await runner.RunAsync(request);

        if (result.IsSuccess)
        {
            toasts.Success($"Tag {context.Name} deleted");
        }
    }

    private async Task<bool> DeleteCoreAsync(MenuRefContext context, CancellationToken token)
    {
        await tags.DeleteAsync(context.Repo, context.Name, token);
        return true;
    }

    private async Task DeleteOnRemoteAsync(MenuRefContext context)
    {
        string? remote = await ChooseRemoteAsync(context, DeleteOnRemoteChoice(context));

        if (remote is null)
        {
            return;
        }

        var question = new DangerDialogRequest(
            $"Delete tag {context.Name} on {remote}?",
            "The tag is removed from the server for everyone. Teammates who already fetched it keep their copy until they prune.",
            "Delete on server",
            "Cancel");

        if (!await safety.ConfirmDestructiveAsync(SafetyAction.DeleteRemoteRef, question))
        {
            return;
        }

        var request = new OperationRequest<bool>($"Deleting tag {context.Name} on {remote}", async (_, token) => await DeleteRemoteCoreAsync(context, remote, token), RepoChangeFlags.Refs);
        OperationRunResult<bool> result = await runner.RunAsync(request);

        if (result.IsSuccess)
        {
            toasts.Success($"Tag {context.Name} deleted on {remote}");
        }
    }

    private async Task<bool> DeleteRemoteCoreAsync(MenuRefContext context, string remote, CancellationToken token)
    {
        await tags.DeleteRemoteAsync(context.Repo, remote, context.Name, token);
        return true;
    }

    private static RemoteChoice PushChoice(MenuRefContext context)
    {
        return new RemoteChoice($"Push tag {context.Name}", "Which remote should get the tag?", "Push", "This repository has no remote to push the tag to.");
    }

    private static RemoteChoice DeleteOnRemoteChoice(MenuRefContext context)
    {
        return new RemoteChoice($"Delete tag {context.Name} on a remote", "Which remote should lose the tag?", "Choose", "This repository has no remote to delete the tag from.");
    }

    private async Task<string?> ChooseRemoteAsync(MenuRefContext context, RemoteChoice choice)
    {
        RepoRefs current = await refs.GetRefsAsync(context.Repo, CancellationToken.None);
        List<string> remotes = current.RemoteBranches.Select(branch => branch.Remote).Distinct(StringComparer.Ordinal).ToList();

        if (remotes.Count == 0)
        {
            toasts.Warning(choice.NoRemoteText);
            return null;
        }

        if (remotes.Count == 1)
        {
            return remotes[0];
        }

        var choices = remotes.Select(name => new DialogChoice(name, null)).ToList();
        int? picked = await dialogs.ChooseAsync(new ChoiceDialogRequest(choice.Title, choice.Question, choices, 0, choice.ConfirmText));
        return picked is { } index ? remotes[index] : null;
    }

    private sealed record RemoteChoice(string Title, string Question, string ConfirmText, string NoRemoteText);
}
