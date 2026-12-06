using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Core.Tag;

/// <summary>Registers the tag services.</summary>
public static class TagRegistration
{
    public static IServiceCollection AddTagServices(this IServiceCollection services)
    {
        services.AddSingleton<ITagService, TagService>();
        return services;
    }
}
