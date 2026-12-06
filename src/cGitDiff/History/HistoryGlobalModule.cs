using cGitDiff.Core.History;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.History;

/// <summary>Registers the Global map: its loader, the text metrics shared by layout and canvas, and the factory the History page uses.</summary>
public static class HistoryGlobalModule
{
    public static IServiceCollection AddHistoryGlobalFeature(this IServiceCollection services)
    {
        services.AddHistoryGlobalServices();
        services.AddSingleton<HistoryGlobalGlyphText>();
        services.AddScoped<HistoryGlobalViewModelFactory>();
        return services;
    }
}
