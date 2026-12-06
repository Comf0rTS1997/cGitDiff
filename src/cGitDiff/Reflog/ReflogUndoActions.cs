using cGitDiff.Core.Undo;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Safety;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Reflog;

/// <summary>Undo last operation: shows exactly what will run, asks, then runs it; one per window.</summary>
public sealed class ReflogUndoActions : IOperationUndo
{
    public const string NothingToUndoMessage = "There is nothing to undo.";

    private const string ConfirmTitle = "Undo last operation?";
    private const string ConfirmText = "Undo";
    private const string CancelText = "Cancel";
    private const string WillRunText = "This runs:";
    private const string HardSwitch = "--hard";

    private readonly IWorkspace workspace;
    private readonly IUndoService undo;
    private readonly IDialogService dialogs;
    private readonly ISafetyGuard safety;
    private readonly IOperationRunner runner;
    private readonly IToastService toasts;

    public ReflogUndoActions(IWorkspace workspace, IUndoService undo, IDialogService dialogs, ISafetyGuard safety, IOperationRunner runner, IToastService toasts)
    {
        this.workspace = workspace;
        this.undo = undo;
        this.dialogs = dialogs;
        this.safety = safety;
        this.runner = runner;
        this.toasts = toasts;
    }

    public bool HasRepository => workspace.Repo is not null;

    public async Task UndoLastAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var plan = await undo.GetPlanAsync(repo, CancellationToken.None);

        if (plan is null)
        {
            toasts.Info(NothingToUndoMessage);
            return;
        }

        if (!await ConfirmAsync(plan))
        {
            return;
        }

        var result = await runner.RunWriteAsync($"Undo: {plan.Description}", false, token => undo.UndoAsync(repo, plan, token));

        if (result.IsSuccess)
        {
            toasts.Success($"Undone: {plan.Description}");
        }
    }

    /// <summary>A hard reset throws away uncommitted work whatever the plan says, so it gets the danger dialog too.</summary>
    private static bool DiscardsWork(UndoPlan plan)
    {
        return plan.DiscardsChanges || plan.Steps.Any(step => step.Args.Contains(HardSwitch));
    }

    private Task<bool> ConfirmAsync(UndoPlan plan)
    {
        var commands = plan.Steps.Select(step => step.CommandLine).ToList();

        if (DiscardsWork(plan))
        {
            var consequence = $"{plan.Description} Uncommitted changes in the working tree are discarded. {WillRunText}";
            return safety.ConfirmDestructiveAsync(SafetyAction.HardReset, new DangerDialogRequest(ConfirmTitle, consequence, ConfirmText, CancelText) { Items = commands });
        }

        var message = $"{plan.Description}{Environment.NewLine}{Environment.NewLine}{WillRunText}{Environment.NewLine}{string.Join(Environment.NewLine, commands)}";
        return dialogs.ConfirmAsync(new ConfirmDialogRequest(ConfirmTitle, message, ConfirmText, CancelText));
    }
}
