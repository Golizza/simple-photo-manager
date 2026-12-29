using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// One row of the camera names on the settings screen: the model written in the photos and the name the user gave it.
/// </summary>
public sealed partial class SettingsCameraAlias : ObservableObject
{
    private readonly Action<SettingsCameraAlias> _renamed;
    private readonly Action<SettingsCameraAlias> _removed;
    private readonly bool _ready;

    /// <summary>
    /// Creates the row.
    /// </summary>
    /// <param name="model">The camera model as written in the photos.</param>
    /// <param name="name">The name the user gave to the model.</param>
    /// <param name="renamed">Called after the user changed <see cref="Name"/>.</param>
    /// <param name="removed">Called when the user removes the row.</param>
    internal SettingsCameraAlias(
        string model, string name, Action<SettingsCameraAlias> renamed, Action<SettingsCameraAlias> removed)
    {
        Model = model;
        Name = name;
        _renamed = renamed;
        _removed = removed;
        ModelText = string.Format(CultureInfo.CurrentCulture, Strings.Settings_CameraModel, model);
        NameHint = string.Format(CultureInfo.CurrentCulture, Strings.Settings_CameraNameTip, model);
        _ready = true;
    }

    /// <summary>
    /// Gets the camera model as written in the photos.
    /// </summary>
    public string Model { get; }

    /// <summary>
    /// Gets the line that names the model, for example "Máy ghi là ILCE-7C".
    /// </summary>
    public string ModelText { get; }

    /// <summary>
    /// Gets the tooltip of the name box.
    /// </summary>
    public string NameHint { get; }

    /// <summary>
    /// Gets or sets the name used in folder names instead of the model; empty removes the name.
    /// </summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>
    /// Tells the settings screen that the user changed the name, so it is saved at once.
    /// </summary>
    /// <param name="value">The new name.</param>
    partial void OnNameChanged(string value)
    {
        if (_ready)
        {
            _renamed(this);
        }
    }

    /// <summary>
    /// Removes the name, so the model written in the photos is used again.
    /// </summary>
    [RelayCommand]
    private void Remove() => _removed(this);
}
