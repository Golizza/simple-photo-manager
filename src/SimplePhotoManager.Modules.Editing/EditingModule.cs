using Microsoft.Extensions.DependencyInjection;

namespace SimplePhotoManager.Modules.Editing;

/// <summary>
/// Registers the services of the editing module.
/// </summary>
public static class EditingModule
{
    /// <summary>
    /// Adds the editing module services to a service collection.
    /// </summary>
    /// <param name="services">The collection to add the services to.</param>
    /// <returns>The same <paramref name="services"/> collection, for chaining.</returns>
    public static IServiceCollection AddEditingModule(this IServiceCollection services)
    {
        services.AddSingleton<IPhotoRenderer, PhotoRenderer>();
        // IAppDataFiles, ICardGuard and TimeProvider come from the platform registration of the host.
        services.AddSingleton<IEditStore, EditStore>();
        return services;
    }
}
