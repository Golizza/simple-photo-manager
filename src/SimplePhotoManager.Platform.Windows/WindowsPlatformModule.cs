using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SimplePhotoManager.SharedKernel;
using System.Runtime.Versioning;

namespace SimplePhotoManager.Platform.Windows;

/// <summary>
/// Registers the services that need Windows.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsPlatformModule
{
    /// <summary>
    /// Adds the memory card watcher, the memory card guard, the Recycle Bin, the file associations, the default
    /// apps page, File Explorer and the Windows Text size. Call it after <c>AddCommonPlatform</c> so that these replace the stand-ins, and the system clock
    /// when no other clock is registered.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddWindowsPlatform(this IServiceCollection services)
    {
        services.AddSingleton<IVolumeWatcher, WindowsVolumeWatcher>();
        services.AddSingleton<ICardGuard, WindowsCardGuard>();
        services.AddSingleton<IRecycleBin, WindowsRecycleBin>();
        services.AddSingleton<IFileAssociations, WindowsFileAssociations>();
        services.AddSingleton<IDefaultAppSettings, WindowsDefaultAppSettings>();
        services.AddSingleton<IFileExplorer, WindowsFileExplorer>();
        services.AddSingleton<ISystemTextScale, WindowsSystemTextScale>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
