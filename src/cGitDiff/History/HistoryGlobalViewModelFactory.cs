using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.History;

/// <summary>Creates the Global view model of one History page, handing it the page as its host and resolving everything else from the page's scope.</summary>
public sealed class HistoryGlobalViewModelFactory
{
    private readonly IServiceProvider services;

    public HistoryGlobalViewModelFactory(IServiceProvider services)
    {
        this.services = services;
    }

    public HistoryGlobalViewModel Create(IHistoryGlobalHost host)
    {
        return ActivatorUtilities.CreateInstance<HistoryGlobalViewModel>(services, host);
    }
}
