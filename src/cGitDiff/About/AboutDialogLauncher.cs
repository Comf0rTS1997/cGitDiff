using cGitDiff.Dialogs;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.About;

/// <summary>Shows the About dialog over a window.</summary>
public sealed class AboutDialogLauncher
{
    private const string Title = "About cGitDiff";
    private const string CloseText = "Close";
    private const string CopyText = "Copy version info";

    private readonly IServiceProvider services;

    public AboutDialogLauncher(IServiceProvider services)
    {
        this.services = services;
    }

    public async Task ShowAsync(IDialogService dialogs)
    {
        try
        {
            using var scope = services.CreateScope();
            var viewModel = scope.ServiceProvider.GetRequiredService<AboutViewModel>();
            var content = new AboutDialogContent { DataContext = viewModel };
            await dialogs.ShowCustomAsync(new CustomDialogRequest(string.Empty, content, string.Empty, CloseText)
            {
                SecondaryText = CopyText,
                SecondaryAction = () => viewModel.CopyVersionInfoCommand.Execute(null),
            });
        }
        catch (Exception exception)
        {
            // This runs as a fire-and-forget command of the menu, so a failure is shown to the user instead of lost.
            await dialogs.ShowErrorAsync(ErrorDialogRequest.FromException(Title, exception));
        }
    }
}
