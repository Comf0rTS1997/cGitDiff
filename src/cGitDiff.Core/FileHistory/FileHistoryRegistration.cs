using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.FileHistory;

/// <summary>Registers the file history service.</summary>
public static class FileHistoryRegistration
{
    public static IServiceCollection AddFileHistoryServices(this IServiceCollection services)
    {
        services.AddSingleton<IFileHistoryService, FileHistoryService>();
        return services;
    }
}
