using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// Registers the services of the import module.
/// </summary>
public static class ImportModule
{
    /// <summary>
    /// Adds the source scanner, the import planner, the import history, the import runner and the system clock
    /// when no other clock is registered.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddImportModule(this IServiceCollection services)
    {
        services.AddSingleton<ISourceScanner, SourceScanner>();
        services.AddSingleton<IImportPlanner, ImportPlanner>();
        services.AddSingleton<IImportHistory, ImportHistory>();
        services.AddSingleton<IImportRunner, ImportRunner>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
