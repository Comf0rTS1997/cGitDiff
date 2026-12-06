using System.Diagnostics;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Platform;
using cGitDiff.RichText;
using Wpf.Ui.Controls;

namespace cGitDiff.Toasts;

/// <summary>One per shell window; toasts raised before the window attached its presenter wait in a queue.</summary>
public sealed class ToastService : IToastService
{
    private static readonly TimeSpan ErrorTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan ActionTimeout = TimeSpan.FromSeconds(7);
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(4);

    private readonly IPlatformUiDispatcher dispatcher;
    private readonly Queue<(ToastKind Kind, RichTextLine Text, ToastAction? Action)> pending = new();
    private SnackbarPresenter? presenter;

    public ToastService(IPlatformUiDispatcher dispatcher)
    {
        this.dispatcher = dispatcher;
    }

    public void AttachHost(SnackbarPresenter presenter)
    {
        this.presenter = presenter;
        while (pending.Count > 0)
        {
            var (kind, text, action) = pending.Dequeue();
            ShowNow(presenter, kind, text, action);
        }
    }

    public void Show(ToastKind kind, RichTextLine text)
    {
        dispatcher.Post(() => ShowOrQueue(kind, text, null));
    }

    public void Show(ToastKind kind, RichTextLine text, ToastAction action)
    {
        dispatcher.Post(() => ShowOrQueue(kind, text, action));
    }

    private void ShowOrQueue(ToastKind kind, RichTextLine text, ToastAction? action)
    {
        if (presenter is null)
        {
            Trace.TraceWarning($"A toast was raised before its window attached a presenter: {text.ToPlain()}");
            pending.Enqueue((kind, text, action));
            return;
        }

        ShowNow(presenter, kind, text, action);
    }

    private static void ShowNow(SnackbarPresenter host, ToastKind kind, RichTextLine text, ToastAction? action)
    {
        var toast = new Snackbar(host)
        {
            Appearance = ControlAppearance.Secondary,
            Icon = IconOf(kind),
            Timeout = TimeoutOf(kind, action),
        };
        toast.Content = new ToastMessage(text, action?.Label, action is null ? null : new AsyncRelayCommand(() => RunAsync(host, action)));
        toast.Show();
    }

    private static async Task RunAsync(SnackbarPresenter host, ToastAction action)
    {
        action.Invoke();
        await host.HideCurrent();
    }

    private static TimeSpan TimeoutOf(ToastKind kind, ToastAction? action)
    {
        if (action is not null)
        {
            return ActionTimeout;
        }

        return kind == ToastKind.Error ? ErrorTimeout : DefaultTimeout;
    }

    // Only the icon carries the kind; the toast itself stays the neutral flyout.
    private static SymbolIcon IconOf(ToastKind kind)
    {
        var icon = new SymbolIcon(ToSymbol(kind));
        icon.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, ToBrushKey(kind));
        return icon;
    }

    private static string ToBrushKey(ToastKind kind) => kind switch
    {
        ToastKind.Success => "OkBrush",
        ToastKind.Warning => "WarnBrush",
        ToastKind.Error => "DangerBrush",
        _ => "AccentBrush",
    };

    private static SymbolRegular ToSymbol(ToastKind kind) => kind switch
    {
        ToastKind.Success => SymbolRegular.CheckmarkCircle24,
        ToastKind.Warning => SymbolRegular.Warning24,
        ToastKind.Error => SymbolRegular.ErrorCircle24,
        _ => SymbolRegular.Info24,
    };
}
