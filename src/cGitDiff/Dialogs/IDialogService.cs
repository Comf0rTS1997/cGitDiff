using Wpf.Ui.Controls;

namespace cGitDiff.Dialogs;

/// <summary>Modal questions and errors shown over the window of the scope that owns the service.</summary>
public interface IDialogService
{
    /// <summary>Gives the service the dialog host of its window; showing a dialog before that throws.</summary>
    void AttachHost(ContentDialogHost host);

    /// <summary>True when the user confirmed.</summary>
    Task<bool> ConfirmAsync(ConfirmDialogRequest request);

    /// <summary>True when the user confirmed; focus starts on Cancel.</summary>
    Task<bool> ConfirmDangerAsync(DangerDialogRequest request);

    Task ShowErrorAsync(ErrorDialogRequest request);

    /// <summary>The entered text, or null when the user cancelled.</summary>
    Task<string?> PromptTextAsync(PromptDialogRequest request);

    /// <summary>The index of the picked choice, or null when the user cancelled.</summary>
    Task<int?> ChooseAsync(ChoiceDialogRequest request);

    /// <summary>True when the user confirmed.</summary>
    Task<bool> ShowCustomAsync(CustomDialogRequest request);
}
