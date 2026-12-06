using cGitDiff.Dialogs;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Settings;

/// <summary>Shows the Settings dialog over a window and writes the values when the user saves.</summary>
public sealed class SettingsDialogLauncher
{
    private const string Title = "Settings";
    private const string SaveText = "Save";
    private const string CancelText = "Cancel";

    private readonly IServiceProvider services;

    public SettingsDialogLauncher(IServiceProvider services)
    {
        this.services = services;
    }

    public async Task ShowAsync(IDialogService dialogs)
    {
        try
        {
            using var scope = services.CreateScope();
            var viewModel = scope.ServiceProvider.GetRequiredService<SettingsViewModel>();
            var content = new SettingsDialogContent { DataContext = viewModel };
            if (!await dialogs.ShowCustomAsync(new CustomDialogRequest(Title, content, SaveText, CancelText)))
            {
                return;
            }

            var problems = await viewModel.SaveAsync();
            if (problems.Count > 0)
            {
                await dialogs.ShowErrorAsync(new ErrorDialogRequest(Title, string.Join(Environment.NewLine, problems), null));
            }
        }
        catch (Exception exception)
        {
            // This runs as a fire-and-forget command of the menu, so a failure is shown to the user instead of lost.
            await dialogs.ShowErrorAsync(ErrorDialogRequest.FromException(Title, exception));
        }
    }
}
