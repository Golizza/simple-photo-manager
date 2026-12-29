using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimplePhotoManager.Modules.Editing;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// One of the seven crop shapes offered in crop mode: its label, whether it is the one chosen and the command that
/// chooses it.
/// </summary>
public sealed partial class CropAspectOption : ObservableObject
{
    private readonly Action<CropAspect> _select;

    /// <summary>
    /// Creates an option.
    /// </summary>
    /// <param name="aspect">The crop shape the option stands for.</param>
    /// <param name="label">The text of its button.</param>
    /// <param name="select">Called with <paramref name="aspect"/> when the user chooses the option.</param>
    internal CropAspectOption(CropAspect aspect, string label, Action<CropAspect> select)
    {
        Aspect = aspect;
        Label = label;
        _select = select;
    }

    /// <summary>
    /// Gets the crop shape the option stands for.
    /// </summary>
    public CropAspect Aspect { get; }

    /// <summary>
    /// Gets the text of the button, for example "Tự do" or "4:5".
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// Gets a value indicating whether this shape is the one the crop frame keeps now.
    /// </summary>
    [ObservableProperty]
    public partial bool IsSelected { get; internal set; }

    /// <summary>
    /// Chooses this shape for the crop frame, from its button.
    /// </summary>
    [RelayCommand]
    private void Select() => _select(Aspect);
}
