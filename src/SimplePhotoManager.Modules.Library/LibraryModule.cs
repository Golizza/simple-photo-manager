using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SimplePhotoManager.Modules.Library;

/// <summary>
/// Registers the services of the library module.
/// </summary>
public static class LibraryModule
{
    /// <summary>
    /// Adds the photo folder listing, the store of "Pick" marks and the system clock when no other clock is
    /// registered.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddLibraryModule(this IServiceCollection services)
    {
        services.AddSingleton<IPhotoFolder, PhotoFolder>();
        services.AddSingleton<IPickStore, PickStore>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
