using System.ComponentModel;
using Avalonia.Controls;
using SimplePhotoManager.Presentation;

namespace SimplePhotoManager.App;

/// <summary>
/// The only window of the app; screens, notices and questions are shown inside it.
/// </summary>
internal sealed partial class MainWindow : Window
{
    private ShellViewModel? _shell;
    private WindowState _stateBeforeFullScreen = WindowState.Normal;

    /// <summary>
    /// Set once the user agreed to quit, so the close that follows is not asked about again.
    /// </summary>
    private bool _exitConfirmed;

    /// <summary>
    /// Set while the question about unsaved edits is open.
    /// </summary>
    private bool _confirmingExit;

    /// <summary>
    /// Creates the window from its markup.
    /// </summary>
    public MainWindow() => InitializeComponent();

    /// <summary>
    /// Covers the window content with a question box, so the user answers it before doing anything else.
    /// </summary>
    /// <param name="content">The question box to show.</param>
    public void ShowOverlay(Control content)
    {
        OverlayContent.Content = content;
        OverlayHost.IsVisible = true;
    }

    /// <summary>
    /// Removes the question box shown by <see cref="ShowOverlay"/>.
    /// </summary>
    public void HideOverlay()
    {
        OverlayHost.IsVisible = false;
        OverlayContent.Content = null;
    }

    /// <inheritdoc/>
    /// <remarks>Follows the full screen state of the new shell.</remarks>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_shell is not null)
        {
            _shell.PropertyChanged -= _OnShellPropertyChanged;
        }

        _shell = DataContext as ShellViewModel;
        if (_shell is not null)
        {
            _shell.PropertyChanged += _OnShellPropertyChanged;
            _ApplyFullScreen();
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The first close is held back while the shell asks whether edits that could not be saved may be lost; the
    /// window closes again by itself once the user agrees, or at once when nothing is unsaved.
    /// </remarks>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || _exitConfirmed || _shell is null)
        {
            return;
        }

        e.Cancel = true;
        if (_confirmingExit)
        {
            // The question is already open; a second click on the close button waits for its answer.
            return;
        }

        _ = _ConfirmAndCloseAsync(_shell);
    }

    /// <summary>
    /// Asks the shell whether the app may quit, then closes the window when it may.
    /// </summary>
    /// <param name="shell">The shell view model of the window.</param>
    /// <returns>A task that completes when the window was closed or the user chose to stay.</returns>
    private async Task _ConfirmAndCloseAsync(ShellViewModel shell)
    {
        _confirmingExit = true;
        bool quit;
        try
        {
            quit = await shell.ConfirmExitAsync();
        }
        finally
        {
            _confirmingExit = false;
        }

        if (quit)
        {
            _exitConfirmed = true;
            Close();
        }
    }

    /// <summary>
    /// Enters or leaves full screen when the shell asks for it.
    /// </summary>
    /// <param name="sender">The shell view model.</param>
    /// <param name="e">The name of the property that changed.</param>
    private void _OnShellPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellViewModel.IsFullScreen))
        {
            _ApplyFullScreen();
        }
    }

    /// <summary>
    /// Makes the window fill the screen, or gives it back the state it had before.
    /// </summary>
    private void _ApplyFullScreen()
    {
        var wanted = _shell?.IsFullScreen == true;
        if (wanted == (WindowState == WindowState.FullScreen))
        {
            return;
        }

        if (wanted)
        {
            _stateBeforeFullScreen = WindowState;
            WindowState = WindowState.FullScreen;
        }
        else
        {
            WindowState = _stateBeforeFullScreen;
        }
    }
}
