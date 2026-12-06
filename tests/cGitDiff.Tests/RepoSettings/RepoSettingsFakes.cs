using cGitDiff.Dialogs;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.RepoSettings;

/// <summary>A dialog service that answers prompts and choices from queues and keeps every request a test wants to look at.</summary>
public sealed class ScriptedDialogs : IDialogService
{
    public Queue<string?> PromptAnswers { get; } = new();

    public Queue<int?> ChoiceAnswers { get; } = new();

    public List<PromptDialogRequest> Prompts { get; } = [];

    public List<ChoiceDialogRequest> Choices { get; } = [];

    public void AttachHost(ContentDialogHost host)
    {
    }

    public Task<bool> ConfirmAsync(ConfirmDialogRequest request) => Task.FromResult(true);

    public Task<bool> ConfirmDangerAsync(DangerDialogRequest request) => Task.FromResult(true);

    public Task ShowErrorAsync(ErrorDialogRequest request) => Task.CompletedTask;

    public Task<string?> PromptTextAsync(PromptDialogRequest request)
    {
        Prompts.Add(request);
        return Task.FromResult(PromptAnswers.Count > 0 ? PromptAnswers.Dequeue() : null);
    }

    public Task<int?> ChooseAsync(ChoiceDialogRequest request)
    {
        Choices.Add(request);
        return Task.FromResult(ChoiceAnswers.Count > 0 ? ChoiceAnswers.Dequeue() : null);
    }

    public Task<bool> ShowCustomAsync(CustomDialogRequest request) => Task.FromResult(true);
}
