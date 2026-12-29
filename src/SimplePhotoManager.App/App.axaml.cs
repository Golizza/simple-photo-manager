using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.App.Composition;
using SimplePhotoManager.Presentation;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.App;

/// <summary>
/// The Avalonia application: builds the services and opens the main window.
/// </summary>
internal sealed partial class App : Application
{

    /// <summary>
    /// A key that only the color sets define, used to find the color set among the merged dictionaries.
    /// </summary>
    private const string _ColorProbeKey = "Spm.Primary";

    /// <summary>
    /// The text size resources that follow the Windows Text size (ui-spec §3.5); icon sizes are left out on purpose.
    /// </summary>
    private static readonly string[] _TextSizeKeys =
    [
        "Spm.FontSize.Caption",
        "Spm.FontSize.Body",
        "Spm.FontSize.Subtitle",
        "Spm.LineHeight.Caption",
        "Spm.LineHeight.Body",
        "Spm.LineHeight.Subtitle",
        "ControlContentThemeFontSize",
    ];

    private IResourceProvider? _stitchColors;
    private IResourceProvider? _windows11Colors;

    /// <summary>
    /// Gets the services built by <see cref="Program"/>; <see langword="null"/> when the app builds its own, as in the previewer.
    /// </summary>
    public ServiceProvider? Services { get; init; }

    /// <summary>
    /// Gets the full path of the file or folder given on the command line; <see langword="null"/> to open the
    /// default screen.
    /// </summary>
    public string? StartupPath { get; init; }

    /// <summary>
    /// Gets the lock of this app, which receives the paths of later launches; <see langword="null"/> when this app
    /// is not the first one or runs without the lock.
    /// </summary>
    public SingleInstance? Instance { get; init; }

    /// <inheritdoc/>
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc/>
    /// <remarks>
    /// A path from the command line is opened before the window is created, so a photo starts decoding while the
    /// window is built. Card watching starts once the window is open and, for a photo, once it is shown, so it does
    /// not delay the first paint. Photos sent by later launches open in this window, which comes to the front.
    /// </remarks>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = Services ?? AppServices.Build();
            var settings = services.GetRequiredService<ISettingsStore>();
            _ApplyLanguage(settings.Current.Language);
            _FollowTheme(settings);
            _ApplyTextScale(services.GetRequiredService<ISystemTextScale>().Factor);
            var shell = services.GetRequiredService<ShellViewModel>();
            if (StartupPath is { } path)
            {
                shell.OpenViewing(path);
            }

            var window = new MainWindow { DataContext = shell };
            services.GetRequiredService<AvaloniaDialogs>().Attach(window);
            _StartWhenReady(window, shell.Viewing, services.GetRequiredService<IVolumeWatcher>().Start);
            var navigator = services.GetRequiredService<INavigator>();
            Instance?.Listen(laterPath => Dispatcher.UIThread.Post(() => _OpenFromLaterLaunch(window, navigator, laterPath)));
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => services.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Runs the start-up work that can wait once the window is open and no photo opened by path waits to be shown,
    /// after the pending paint.
    /// </summary>
    /// <param name="window">The main window.</param>
    /// <param name="viewing">The viewing screen, which tells when the photo opened by path is shown.</param>
    /// <param name="work">The work to run once.</param>
    private static void _StartWhenReady(MainWindow window, ViewingViewModel viewing, Action work)
    {
        var opened = false;
        var started = false;

        void TryStart()
        {
            if (started || !opened || viewing.IsFirstPhotoPending)
            {
                return;
            }

            started = true;
            viewing.PropertyChanged -= OnViewingChanged;

            // Background priority lets the photo that just came be drawn first.
            Dispatcher.UIThread.Post(work, DispatcherPriority.Background);
        }

        void OnViewingChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ViewingViewModel.IsFirstPhotoPending))
            {
                TryStart();
            }
        }

        viewing.PropertyChanged += OnViewingChanged;
        window.Opened += (_, _) =>
        {
            opened = true;
            TryStart();
        };
    }

    /// <summary>
    /// Opens the photo sent by a later launch and brings the window to the front.
    /// </summary>
    /// <param name="window">The main window.</param>
    /// <param name="navigator">The navigator that opens the viewing screen.</param>
    /// <param name="path">The full path of the photo, or an empty string when the later launch had none.</param>
    private static void _OpenFromLaterLaunch(Window window, INavigator navigator, string path)
    {
        if (path.Length > 0)
        {
            navigator.OpenViewing(path);
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Show();
        window.Activate();
    }

    /// <summary>
    /// Applies the saved appearance now and again every time the user chooses another one.
    /// </summary>
    /// <param name="settings">The settings store that keeps <see cref="AppSettings.Theme"/>.</param>
    /// <remarks>Runs before the main window is created, so the first paint already has the chosen colors.</remarks>
    private void _FollowTheme(ISettingsStore settings)
    {
        var applied = settings.Current.Theme;
        _ApplyTheme(applied);
        settings.Changed += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            var theme = settings.Current.Theme;
            if (!string.Equals(theme, applied, StringComparison.Ordinal))
            {
                applied = theme;
                _ApplyTheme(theme);
            }
        });
    }

    /// <summary>
    /// Loads the color set and sets the light or dark mode of the chosen appearance; views follow at once because
    /// they only use dynamic resources.
    /// </summary>
    /// <param name="theme">The value of <see cref="AppSettings.Theme"/>; <see langword="null"/> or an unknown value
    /// keeps the default colors and follows the Windows light or dark mode.</param>
    private void _ApplyTheme(string? theme)
    {
        var (windows11, variant) = theme switch
        {
            "default-light" => (false, ThemeVariant.Light),
            "default-dark" => (false, ThemeVariant.Dark),
            "windows11-light" => (true, ThemeVariant.Light),
            "windows11-dark" => (true, ThemeVariant.Dark),
            _ => (false, ThemeVariant.Default),
        };

        var merged = Resources.MergedDictionaries;

        // The color set is the merged dictionary that defines Spm.Primary; Tokens.axaml must stay after it.
        var index = -1;
        for (var i = 0; i < merged.Count; i++)
        {
            if (merged[i].TryGetResource(_ColorProbeKey, ThemeVariant.Light, out _))
            {
                index = i;
                break;
            }
        }

        // The first set found is the default one loaded by App.axaml; keeping it avoids loading it a second time.
        if (index >= 0 && _stitchColors is null)
        {
            _stitchColors = merged[index];
        }

        var colors = windows11
            ? _windows11Colors ??= new Themes.Windows11Colors()
            : _stitchColors ??= new Themes.StitchColors();

        if (index < 0)
        {
            merged.Insert(0, colors);
        }
        else if (!ReferenceEquals(merged[index], colors))
        {
            merged[index] = colors;
        }

        RequestedThemeVariant = variant;
    }

    /// <summary>
    /// Multiplies every text size and line height resource by the Windows Text size, rounded to half a pixel.
    /// </summary>
    /// <param name="factor">The value of <see cref="ISystemTextScale.Factor"/>.</param>
    /// <remarks>
    /// Runs once, before the main window is created; a later change of Text size applies on the next start. The new
    /// values go in the application dictionary itself, which is searched before the merged Tokens.axaml and the
    /// Fluent theme, so every <c>DynamicResource</c> picks them up.
    /// </remarks>
    private void _ApplyTextScale(double factor)
    {
        if (factor == 1.0 || !double.IsFinite(factor) || factor <= 0)
        {
            return;
        }

        foreach (var key in _TextSizeKeys)
        {
            if (Resources.TryGetResource(key, null, out var value) && value is double size)
            {
                Resources[key] = Math.Round(size * factor * 2, MidpointRounding.AwayFromZero) / 2;
            }
        }
    }

    /// <summary>
    /// Sets the culture of the app from the language setting, so every window reads its texts in that language.
    /// </summary>
    /// <param name="language">The value of <see cref="AppSettings.Language"/>.</param>
    /// <remarks>Must run before the main window is created; a change of language applies on the next start.</remarks>
    private static void _ApplyLanguage(string language)
    {
        var culture = Strings.ResolveCulture(language, CultureInfo.InstalledUICulture);
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
    }
}
