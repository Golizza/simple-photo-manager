using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Imaging;

/// <summary>
/// Registers the services that read images with external libraries.
/// </summary>
public static class ImagingModule
{
    /// <summary>
    /// Adds the metadata reader, the image decoder and the export encoder. The decoder needs an
    /// <see cref="IReadOnlyFiles"/>, which the platform registers; the encoder needs an <see cref="IPhotoRenderer"/>,
    /// which the editing module registers.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddImaging(this IServiceCollection services)
    {
        services.AddSingleton<IMetadataReader, MetadataReader>();
        services.AddSingleton<IImageDecoder, ImageDecoder>();
        services.AddSingleton<IExportEncoder, ExportEncoder>();
        return services;
    }
}
