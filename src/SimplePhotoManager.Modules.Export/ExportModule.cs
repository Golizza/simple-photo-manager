using Microsoft.Extensions.DependencyInjection;

namespace SimplePhotoManager.Modules.Export;

/// <summary>
/// Registers the services of the export module.
/// </summary>
public static class ExportModule
{
    /// <summary>
    /// Adds the export runner. It needs an <see cref="IExportEncoder"/>, which the imaging registration adds, plus the
    /// file services of the platform and the edit store of the editing module.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddExportModule(this IServiceCollection services)
    {
        services.AddSingleton<IExportRunner, ExportRunner>();
        services.AddSingleton<IOriginalSaver, OriginalSaver>();
        return services;
    }
}
