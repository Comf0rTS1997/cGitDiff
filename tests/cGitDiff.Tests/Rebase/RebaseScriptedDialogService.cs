using cGitDiff.Dialogs;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.Rebase;

/// <summary>A dialog service whose prompt and choice answers a test sets, and that records what it was asked.</summary>
public sealed class RebaseScriptedDialogService : IDialogService
{
    public List<ConfirmDialogRequest> Confirms { get; } = [];

    public List<DangerDialogRequest> Dangers { get; } = [];

    public List<ErrorDialogRequest> Errors { get; } = [];

    public List<CustomDialogRequest> Customs { get; } = [];

    public List<PromptDialogRequest> Prompts { get; } = [];

    public Action<CustomDialogRequest>? OnCustom { get; set; }

    public bool CustomResult { get; set; } = true;

    public bool ConfirmResult { get; set; } = true;

    public bool DangerResult { get; set; } = true;

    /// <summary>The answer of every prompt; null means the user cancelled, and a test that wants the suggested text sets UseInitialText.</summary>
    public string? PromptAnswer { get; set; }

    public bool UseInitialText { get; set; }

    public int? ChoiceAnswer { get; set; }

    public void AttachHost(ContentDialogHost host)
    {
    }

    public Task<bool> ConfirmAsync(ConfirmDialogRequest request)
    {
        Confirms.Add(request);
        return Task.FromResult(ConfirmResult);
    }

    public Task<bool> ConfirmDangerAsync(DangerDialogRequest request)
    {
        Dangers.Add(request);
        return Task.FromResult(DangerResult);
    }

    public Task ShowErrorAsync(ErrorDialogRequest request)
    {
        Errors.Add(request);
        return Task.CompletedTask;
    }

    public Task<string?> PromptTextAsync(PromptDialogRequest request)
    {
        Prompts.Add(request);
        return Task.FromResult(UseInitialText ? request.InitialText : PromptAnswer);
    }

    public Task<int?> ChooseAsync(ChoiceDialogRequest request)
    {
        return Task.FromResult(ChoiceAnswer);
    }

    public Task<bool> ShowCustomAsync(CustomDialogRequest request)
    {
        Customs.Add(request);
        OnCustom?.Invoke(request);
        return Task.FromResult(CustomResult);
    }
}
