using System.Windows.Input;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Toasts;
using Wpf.Ui.Controls;

namespace cGitDiff.RepoSettings;

/// <summary>The repository settings window; it attaches the dialog and toast hosts of its scope and closes on Esc.</summary>
public partial class RepoSettingsWindow : FluentWindow
{
    private readonly RepoSettingsViewModel viewModel;

    public RepoSettingsWindow(RepoSettingsViewModel viewModel, IDialogService dialogs, IToastService toasts)
    {
        this.viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        dialogs.AttachHost(DialogHost);
        toasts.AttachHost(SnackbarHost);
    }

    /// <summary>Shows the settings of the repository; the first section loads at once.</summary>
    public void Start(RepoContext repo)
    {
        viewModel.StartCommand.Execute(repo);
    }

    // Bubbling KeyDown lets an open drop-down consume Esc before it closes the window.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Handled || e.Key != Key.Escape)
        {
            return;
        }

        e.Handled = true;
        Close();
    }
}
