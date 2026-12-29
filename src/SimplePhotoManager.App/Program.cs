using System.Security;
using Avalonia;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.App.Composition;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.App;

/// <summary>
/// Entry point: handles the install commands, hands a path to an app already running, or starts the app.
/// </summary>
internal static class Program
{
    private const string _RegisterOption = "--register";
    private const string _UnregisterOption = "--unregister";
    private const string _OptionPrefix = "--";
    private const int _Success = 0;
    private const int _Failure = 1;

    /// <summary>
    /// Runs <c>--register</c> or <c>--unregister</c> and exits without a window, or opens the app with the file or
    /// folder given as first argument that is not an option, in the window of the app already running when there is
    /// one. A photo is shown before anything else is loaded (docs/architecture.md §11).
    /// </summary>
    /// <param name="args">The command line: one option, a file or folder path, or nothing.</param>
    /// <returns>The exit code: 0 on success.</returns>
    [STAThread]
    public static int Main(string[] args)
    {
        // Building the container creates no service yet, so this costs little before the first window.
        using var services = AppServices.Build();
        if (args is [var option] && _IsOption(option, out var register))
        {
            return _RunAssociations(services.GetRequiredService<IFileAssociations>(), register);
        }

        var path = _StartupPath(args);
        using var instance = new SingleInstance(services.GetRequiredService<IAppPaths>().DataDirectory);
        if (!instance.IsFirst && instance.TrySend(path ?? string.Empty))
        {
            return _Success;
        }

        var app = AppBuilder.Configure(() => new App
        {
            Services = services,
            StartupPath = path,
            Instance = instance.IsFirst ? instance : null,
        });
        return _Configure(app).StartWithClassicDesktopLifetime(args);
    }

    /// <summary>
    /// Builds the application for the Avalonia previewer.
    /// </summary>
    /// <remarks>The previewer calls this method by name; keep the name.</remarks>
    /// <returns>The configured application builder.</returns>
    public static AppBuilder BuildAvaloniaApp() => _Configure(AppBuilder.Configure<App>());

    /// <summary>
    /// Applies the platform options shared by the app and the previewer.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, for chaining.</returns>
    /// <remarks>
    /// The low latency swap chain is asked for first: the default mode only updates 13 times a second while a slider
    /// is dragged and makes stepping to the next photo take 95 ms (PHOTO-0.2, 0.3).
    /// </remarks>
    private static AppBuilder _Configure(AppBuilder builder) =>
        builder
            .UsePlatformDetect()
            .With(new Win32PlatformOptions
            {
                CompositionMode =
                [
                    Win32CompositionMode.LowLatencyDxgiSwapChain,
                    Win32CompositionMode.WinUIComposition,
                    Win32CompositionMode.DirectComposition,
                    Win32CompositionMode.RedirectionSurface,
                ],
            })
            .LogToTrace();

    /// <summary>
    /// Tells whether an argument is one of the install commands.
    /// </summary>
    /// <param name="argument">The argument to check.</param>
    /// <param name="register"><see langword="true"/> for <c>--register</c>, <see langword="false"/> for <c>--unregister</c>.</param>
    /// <returns><see langword="true"/> when the argument is <c>--register</c> or <c>--unregister</c>.</returns>
    private static bool _IsOption(string argument, out bool register)
    {
        register = string.Equals(argument, _RegisterOption, StringComparison.OrdinalIgnoreCase);
        return register || string.Equals(argument, _UnregisterOption, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Registers or unregisters the app in "Open with" and the default apps.
    /// </summary>
    /// <param name="associations">The service that writes the entries.</param>
    /// <param name="register"><see langword="true"/> to register, <see langword="false"/> to unregister.</param>
    /// <returns>0 on success, 1 when the entries could not be written, so the installer can tell.</returns>
    private static int _RunAssociations(IFileAssociations associations, bool register)
    {
        try
        {
            if (register)
            {
                associations.Register();
            }
            else
            {
                associations.Unregister();
            }

            return _Success;
        }
        catch (Exception exception) when (
            exception is UnauthorizedAccessException or IOException or SecurityException or InvalidOperationException)
        {
            return _Failure;
        }
    }

    /// <summary>
    /// Finds the path to open in the command line and makes it absolute, so an app running from another folder can
    /// open it.
    /// </summary>
    /// <param name="args">The command line arguments.</param>
    /// <returns>
    /// The full path of the first argument that is not an option (options start with <c>--</c>), or
    /// <see langword="null"/> when there is none or it is not a valid path.
    /// </returns>
    private static string? _StartupPath(string[] args)
    {
        foreach (var arg in args)
        {
            if (string.IsNullOrWhiteSpace(arg) || arg.StartsWith(_OptionPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            try
            {
                return Path.GetFullPath(arg.Trim('"'));
            }
            catch (Exception exception) when (
                exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return null;
            }
        }

        return null;
    }
}
