using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// Registers the view models and the internal services of the presentation layer.
/// </summary>
public static class PresentationModule
{
    /// <summary>
    /// Adds the settings store, the import screen and the shell, which is also the <see cref="INavigator"/>.
    /// <see cref="IDialogs"/> and <see cref="IUiDispatcher"/> are added by the app.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddPresentationModule(this IServiceCollection services)
    {
        services.TryAddSingleton<IImageClipboard, EmptyImageClipboard>();
        services.AddSingleton<ISettingsStore, SettingsStore>();
        services.AddSingleton<ImportViewModel>();
        services.AddSingleton<ExportViewModel>();
        services.AddSingleton<ViewingViewModel>();
        services.AddSingleton<EditingViewModel>();
        services.AddSingleton<HiddenDataViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<INavigator>(provider => provider.GetRequiredService<ShellViewModel>());
        services.AddSingleton(provider => new Lazy<INavigator>(provider.GetRequiredService<INavigator>));
        return services;
    }
}
