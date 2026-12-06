using cGitDiff.Platform;
using Wpf.Ui.Controls;

namespace cGitDiff.Dialogs;

/// <summary>One per shell or secondary window; dialogs queue so only one shows at a time.</summary>
public sealed class DialogService : IDialogService
{
    private const string NoHostMessage = "This window has not attached a dialog host yet.";
    private const string ErrorCloseText = "OK";
    private const string CancelText = "Cancel";

    private readonly IPlatformClipboardService clipboard;
    private readonly SemaphoreSlim gate = new(1, 1);
    private ContentDialogHost? host;

    public DialogService(IPlatformClipboardService clipboard)
    {
        this.clipboard = clipboard;
    }

    public void AttachHost(ContentDialogHost dialogHost)
    {
        host = dialogHost;
    }

    public async Task<bool> ConfirmAsync(ConfirmDialogRequest request)
    {
        var content = MessageContent(request.Message, [], null);
        var dialog = Create(request.Title, content, request.ConfirmText, request.CancelText);
        dialog.DefaultButton = ContentDialogButton.Primary;
        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    public async Task<bool> ConfirmDangerAsync(DangerDialogRequest request)
    {
        var content = MessageContent(request.Consequence, request.Items, null);
        var dialog = Create(request.Title, content, request.ConfirmText, request.CancelText);
        dialog.PrimaryButtonAppearance = ControlAppearance.Danger;
        dialog.DefaultButton = ContentDialogButton.Close;
        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    public async Task ShowErrorAsync(ErrorDialogRequest request)
    {
        var content = MessageContent(request.Message, [], request.Details);
        var dialog = Create(request.Title, content, string.Empty, ErrorCloseText);
        dialog.CloseButtonAppearance = ControlAppearance.Primary;
        dialog.DefaultButton = ContentDialogButton.Close;
        await ShowAsync(dialog);
    }

    public async Task<string?> PromptTextAsync(PromptDialogRequest request)
    {
        var model = new DialogPromptViewModel(request.Label, request.InitialText, request.Validate);
        var dialog = Create(request.Title, new DialogPromptContent { DataContext = model }, request.ConfirmText, CancelText);
        dialog.DefaultButton = ContentDialogButton.Primary;
        BindConfirmGate(dialog, model);
        var result = await ShowAsync(dialog);
        return result == ContentDialogResult.Primary ? model.Text : null;
    }

    public async Task<int?> ChooseAsync(ChoiceDialogRequest request)
    {
        var model = new DialogChoiceViewModel(request.Message, request.Choices, request.InitialIndex);
        var dialog = Create(request.Title, new DialogChoiceContent { DataContext = model }, request.ConfirmText, CancelText);
        dialog.DefaultButton = ContentDialogButton.Primary;
        var result = await ShowAsync(dialog);
        return result == ContentDialogResult.Primary && model.SelectedIndex >= 0 ? model.SelectedIndex : null;
    }

    public async Task<bool> ShowCustomAsync(CustomDialogRequest request)
    {
        var dialog = Create(request.Title, request.Content, request.ConfirmText, request.CancelText);
        dialog.DefaultButton = ContentDialogButton.Primary;
        if (request.ConfirmText.Length == 0)
        {
            // With no confirm button, Close is the one button and wears the accent.
            dialog.CloseButtonAppearance = ControlAppearance.Primary;
            dialog.DefaultButton = ContentDialogButton.Close;
        }

        AddSecondaryButton(dialog, request);
        if (request.Content is IDialogConfirmGate gateContent)
        {
            BindConfirmGate(dialog, gateContent);
        }

        var result = await ShowAsync(dialog);
        return result == ContentDialogResult.Primary || (result == ContentDialogResult.Secondary && request.SecondaryConfirms);
    }

    internal static void AddSecondaryButton(ContentDialog dialog, CustomDialogRequest request)
    {
        if (request.SecondaryText.Length == 0)
        {
            return;
        }

        dialog.SecondaryButtonText = request.SecondaryText;
        if (request.ConfirmText.Length > 0)
        {
            // Next to a confirm button, Close wears the accent so the two actions read as equals.
            dialog.PrimaryButtonAppearance = ControlAppearance.Secondary;
            dialog.SecondaryButtonAppearance = ControlAppearance.Secondary;
            dialog.CloseButtonAppearance = ControlAppearance.Primary;
            dialog.DefaultButton = ContentDialogButton.Close;
        }

        dialog.Closing += (_, closing) =>
        {
            if (closing.Result != ContentDialogResult.Secondary)
            {
                return;
            }

            closing.Cancel = !request.SecondaryConfirms;
            request.SecondaryAction?.Invoke();
        };
    }

    private DialogMessageContent MessageContent(string message, IReadOnlyList<string> items, string? details)
    {
        return new DialogMessageContent { DataContext = new DialogMessageViewModel(message, items, details, clipboard) };
    }

    private ContentDialog Create(string title, object content, string primaryText, string closeText)
    {
        var dialogHost = host ?? throw new InvalidOperationException(NoHostMessage);
        return new DialogAnimatedContentDialog(dialogHost)
        {
            Title = title,
            Content = content,
            PrimaryButtonText = primaryText,
            CloseButtonText = closeText,
        };
    }

    private static void BindConfirmGate(ContentDialog dialog, IDialogConfirmGate confirmGate)
    {
        dialog.IsPrimaryButtonEnabled = confirmGate.CanConfirm;
        confirmGate.PropertyChanged += (_, _) => dialog.IsPrimaryButtonEnabled = confirmGate.CanConfirm;
    }

    private async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        await gate.WaitAsync();
        try
        {
            return await dialog.ShowAsync(CancellationToken.None);
        }
        finally
        {
            gate.Release();
        }
    }
}
