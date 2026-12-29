using Microsoft.Extensions.DependencyInjection;

namespace SimplePhotoManager.Modules.Presets;

/// <summary>
/// Registers the services of the presets module.
/// </summary>
public static class PresetsModule
{
    /// <summary>
    /// Adds the presets module services to a service collection.
    /// </summary>
    /// <param name="services">The collection to add the services to.</param>
    /// <returns>The same <paramref name="services"/> collection, for chaining.</returns>
    public static IServiceCollection AddPresetsModule(this IServiceCollection services)
    {
        // IAppDataFiles, IAppPaths and TimeProvider come from the platform registration of the host.
        services.AddSingleton<IPresetCatalog, PresetCatalog>();
        services.AddSingleton<IPresetBatch, PresetBatch>();
        return services;
    }
}
