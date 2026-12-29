using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <summary>
/// Registers the file services that work on every operating system.
/// </summary>
public static class CommonPlatformModule
{
    /// <summary>
    /// Adds the read-only file access, the new-file access, the app data paths and the app data file access, plus stand-in <see cref="ICardGuard"/> and
    /// <see cref="IVolumeWatcher"/> that see no memory card, a stand-in <see cref="IRecycleBin"/> that removes
    /// nothing, stand-in <see cref="IFileAssociations"/> and <see cref="IDefaultAppSettings"/> that do nothing, and a
    /// stand-in <see cref="IFileExplorer"/> that opens nothing, and a stand-in <see cref="ISystemTextScale"/> of 1.0.
    /// The stand-ins are only added when no other one is registered yet; one registered later replaces them.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddCommonPlatform(this IServiceCollection services)
    {
        services.AddSingleton<IReadOnlyFiles, ReadOnlyFiles>();
        services.AddSingleton<INewFiles, NewFiles>();
        services.AddSingleton<IAppPaths, AppPaths>();
        services.AddSingleton<IAppDataFiles, AppDataFiles>();
        services.AddSingleton<IOriginalFiles, OriginalFiles>();
        services.AddSingleton<IPhotoDataIndex, PhotoDataIndex>();
        services.AddSingleton<IHiddenDataCleaner, HiddenDataCleaner>();
        services.TryAddSingleton<ICardGuard, EmptyCardGuard>();
        services.TryAddSingleton<IVolumeWatcher, EmptyVolumeWatcher>();
        services.TryAddSingleton<IRecycleBin, EmptyRecycleBin>();
        services.TryAddSingleton<IFileAssociations, EmptyFileAssociations>();
        services.TryAddSingleton<IDefaultAppSettings, EmptyDefaultAppSettings>();
        services.TryAddSingleton<IFileExplorer, EmptyFileExplorer>();
        services.TryAddSingleton<ISystemTextScale, EmptySystemTextScale>();
        return services;
    }
}
