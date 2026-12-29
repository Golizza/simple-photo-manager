using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using SimplePhotoManager.Presentation;

namespace SimplePhotoManager.App;

/// <summary>
/// The settings screen: one card per setting, each change saved at once.
/// </summary>
/// <remarks>
/// Everything is bound to <see cref="SettingsViewModel"/>; the code behind copies the app version, since the
/// clipboard belongs to the user interface (docs/architecture.md §10), and asks for the hidden data to be counted
/// each time the screen is shown.
/// </remarks>
internal sealed partial class SettingsView : UserControl
{
    /// <summary>
    /// Creates the view from its markup.
    /// </summary>
    public SettingsView() => InitializeComponent();

    /// <summary>
    /// Starts following the panel that shows and hides the screen, so the hidden data is counted each time it opens.
    /// </summary>
    /// <param name="e">The attach data.</param>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Parent is Control host)
        {
            host.PropertyChanged += _OnHostPropertyChanged;
        }

        if (IsEffectivelyVisible)
        {
            _MeasureHiddenData();
        }
    }

    /// <summary>
    /// Stops following the panel that shows and hides the screen.
    /// </summary>
    /// <param name="e">The detach data.</param>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (Parent is Control host)
        {
            host.PropertyChanged -= _OnHostPropertyChanged;
        }

        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Counts the hidden data when the panel holding the screen becomes visible.
    /// </summary>
    /// <param name="sender">The panel.</param>
    /// <param name="e">The property change.</param>
    private void _OnHostPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && e.NewValue is true)
        {
            _MeasureHiddenData();
        }
    }

    /// <summary>
    /// Asks the hidden data block to count again, on a background thread, when it is there and idle.
    /// </summary>
    private void _MeasureHiddenData()
    {
        if (DataContext is SettingsViewModel { HiddenData: { } hiddenData } && hiddenData.MeasureCommand.CanExecute(null))
        {
            hiddenData.MeasureCommand.Execute(null);
        }
    }

    /// <summary>
    /// Takes the network location of the row out of the list, from its "Bỏ" button; nothing is deleted on the NAS.
    /// </summary>
    /// <param name="sender">The button of the row.</param>
    /// <param name="e">The click data.</param>
    private void _OnRemoveNetworkLocationClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel settings && sender is Control { DataContext: string path })
        {
            settings.RemoveNetworkLocationCommand.Execute(path);
        }
    }

    /// <summary>
    /// Copies the app version alone, without the words around it, from the "Chép" button.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The click data.</param>
    private async void _OnCopyVersionClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel settings || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        try
        {
            await clipboard.SetTextAsync(settings.AppVersion);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // Another app may hold the clipboard for a moment; the user can simply click again.
        }
    }
}
