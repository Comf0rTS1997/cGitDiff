using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Picker;

/// <summary>Registers what the three status bar pickers of a window share.</summary>
public static class PickerModule
{
    public static IServiceCollection AddPickerFeature(this IServiceCollection services)
    {
        services.AddScoped<PickerCoordinator>();
        services.AddScoped<PickerRefCache>();
        return services;
    }
}
