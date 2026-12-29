using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using SimplePhotoManager.Presentation;

namespace SimplePhotoManager.App.Composition;

/// <summary>
/// Asks the user questions inside the main window and opens the folder picker of the system.
/// </summary>
internal sealed class AvaloniaDialogs : IDialogs
{
    private MainWindow? _window;

    /// <summary>
    /// Sets the window that shows the questions and owns the folder picker.
    /// </summary>
    /// <param name="window">The main window.</param>
    public void Attach(MainWindow window) => _window = window;

    /// <inheritdoc/>
    /// <remarks>The question covers the window content; no new window is opened (UX-1). Without a window the answer is "no".</remarks>
    public Task<bool> ConfirmAsync(string title, string message, string confirmLabel)
    {
        var window = _window;
        if (window is null)
        {
            return Task.FromResult(false);
        }

        var answer = new TaskCompletionSource<bool>();
        var confirm = new Button { Content = confirmLabel, Classes = { "accent" } };
        var cancel = new Button { Content = Strings.Dialog_Cancel };
        var box = new Border
        {
            Classes = { "dialog" },
            Child = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = title, Classes = { "title-sm", "on-surface" }, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = message, Classes = { "body-md", "on-surface" }, TextWrapping = TextWrapping.Wrap },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { confirm, cancel },
                    },
                },
            },
        };

        void Close(bool result)
        {
            window.HideOverlay();
            answer.TrySetResult(result);
        }

        confirm.Click += (_, _) => Close(true);
        cancel.Click += (_, _) => Close(false);
        window.ShowOverlay(box);
        return answer.Task;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The question covers the window content, like <see cref="ConfirmAsync"/>; Enter confirms and Escape cancels.
    /// Without a window the answer is <see langword="null"/>.
    /// </remarks>
    public Task<string?> PromptAsync(string title, string message, string placeholder, string confirmLabel)
    {
        var window = _window;
        if (window is null)
        {
            return Task.FromResult<string?>(null);
        }

        var answer = new TaskCompletionSource<string?>();
        var input = new TextBox { PlaceholderText = placeholder, MinWidth = 360 };
        var confirm = new Button { Content = confirmLabel, Classes = { "accent" }, IsDefault = true };
        var cancel = new Button { Content = Strings.Dialog_Cancel, IsCancel = true };
        var box = new Border
        {
            Classes = { "dialog" },
            Child = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = title, Classes = { "title-sm", "on-surface" }, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = message, Classes = { "body-md", "on-surface" }, TextWrapping = TextWrapping.Wrap },
                    input,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { confirm, cancel },
                    },
                },
            },
        };

        void Close(string? result)
        {
            window.HideOverlay();
            answer.TrySetResult(result);
        }

        confirm.Click += (_, _) => Close(input.Text ?? string.Empty);
        cancel.Click += (_, _) => Close(null);
        window.ShowOverlay(box);

        // The box is only attached once laid out; focus then so the user can type at once.
        Avalonia.Threading.Dispatcher.UIThread.Post(() => input.Focus(), Avalonia.Threading.DispatcherPriority.Loaded);
        return answer.Task;
    }

    /// <inheritdoc/>
    /// <remarks>Uses the folder picker of the system; only local folders are returned.</remarks>
    public async Task<string?> PickFolderAsync(string? start)
    {
        if (_window is null)
        {
            return null;
        }

        var storage = _window.StorageProvider;
        IStorageFolder? startFolder = null;
        if (!string.IsNullOrWhiteSpace(start))
        {
            try
            {
                startFolder = await storage.TryGetFolderFromPathAsync(start);
            }
            catch (ArgumentException)
            {
                // A start folder that no longer exists only means the picker opens somewhere else.
            }
        }

        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            AllowMultiple = false,
            SuggestedStartLocation = startFolder,
        });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }
}
