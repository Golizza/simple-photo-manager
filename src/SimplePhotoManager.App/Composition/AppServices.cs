using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Imaging;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.Modules.Presets;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.Platform.Windows;
using SimplePhotoManager.Presentation;

namespace SimplePhotoManager.App.Composition;

/// <summary>
/// The only place that puts the modules together (docs/architecture.md §4).
/// </summary>
internal static class AppServices
{
    /// <summary>
    /// The memory limit of the cache of photos opened alone: 768 MB of pixels (docs/architecture.md §7).
    /// </summary>
    private const long _ImageCacheBytes = 768L * 1024 * 1024;

    /// <summary>
    /// Registers every module, the platform services, the presentation layer and the app services, then builds the container.
    /// </summary>
    /// <returns>The service provider; the caller disposes it when the app exits.</returns>
    public static ServiceProvider Build()
    {
        var services = new ServiceCollection()
            .AddImportModule()
            .AddLibraryModule()
            .AddEditingModule()
            .AddPresetsModule()
            .AddExportModule()
            .AddImaging()
            .AddCommonPlatform();

        // Registered last, so the Windows services replace the stand-ins of Platform.Common.
        if (OperatingSystem.IsWindows())
        {
            services.AddWindowsPlatform();
        }

        services.AddSingleton(provider => new ImageCache(provider.GetRequiredService<IImageDecoder>(), _ImageCacheBytes));
        services.AddPresentationModule();
        services.AddSingleton<IUiDispatcher, AvaloniaUiDispatcher>();
        services.AddSingleton<AvaloniaDialogs>();
        services.AddSingleton<IDialogs>(provider => provider.GetRequiredService<AvaloniaDialogs>());

        // Registered after the presentation module, so it wins over the stand-in added there.
        services.AddSingleton<IImageClipboard, AvaloniaImageClipboard>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
