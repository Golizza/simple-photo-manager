using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Presets;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// One preset of the strip of the editing screen: its name, its small preview on the photo being edited, whether it is
/// the one in use, and the actions of its menu.
/// </summary>
/// <remarks>
/// The editing view model owns the items; every action is passed back to it.
/// </remarks>
public sealed partial class EditingPreset : ObservableObject
{
    private readonly EditingViewModel _owner;

    /// <summary>
    /// Creates the item of a preset.
    /// </summary>
    /// <param name="owner">The view model that carries out the actions of the item.</param>
    /// <param name="preset">The preset shown.</param>
    internal EditingPreset(EditingViewModel owner, Preset preset)
    {
        _owner = owner;
        Id = preset.Id;
        Settings = preset.Settings;
        IsBuiltIn = preset.BuiltIn;
        Name = PresetNames.Display(preset);
    }

    /// <summary>
    /// Gets the identifier of the preset in the catalog.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the ten adjustments the preset stores, at full intensity.
    /// </summary>
    public AdjustmentSettings Settings { get; }

    /// <summary>
    /// Gets a value indicating whether the preset comes with the app and cannot be renamed, updated or deleted.
    /// </summary>
    public bool IsBuiltIn { get; }

    /// <summary>
    /// Gets a value indicating whether the preset has a menu to rename, update and delete it.
    /// </summary>
    public bool CanManage => !IsBuiltIn;

    /// <summary>
    /// Gets the tooltip of the menu button of the preset.
    /// </summary>
    public string MenuHint => Strings.Editing_PresetMenuHint;

    /// <summary>
    /// Gets the display name of the preset.
    /// </summary>
    [ObservableProperty]
    public partial string Name { get; internal set; }

    /// <summary>
    /// Gets the photo being edited with the preset applied, small; <see langword="null"/> while it is being made.
    /// </summary>
    [ObservableProperty]
    public partial PixelImage? Thumbnail { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the photo shows this preset now, at the intensity of the strip; the item then
    /// gets the accent border.
    /// </summary>
    [ObservableProperty]
    public partial bool IsActive { get; internal set; }

    /// <summary>
    /// Gets the tooltip of "update from this photo", which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string UpdateHint { get; internal set; } = string.Empty;

    /// <summary>
    /// Tells the commands of the item that what they may do has changed.
    /// </summary>
    internal void RefreshCommands()
    {
        ApplyCommand.NotifyCanExecuteChanged();
        UpdateCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Applies the preset to the photo at the intensity of the strip, from a click on the item.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanApply))]
    private void Apply() => _owner.ApplyPreset(this);

    /// <summary>
    /// Asks for a new name of the preset, from its menu.
    /// </summary>
    [RelayCommand]
    private void Rename() => _owner.StartRenamePreset(this);

    /// <summary>
    /// Replaces the adjustments of the preset with those of the photo, from its menu.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanUpdate))]
    private void Update() => _owner.UpdatePreset(this);

    /// <summary>
    /// Deletes the preset after asking the user, from its menu.
    /// </summary>
    /// <returns>A task that completes when the preset was deleted or the user cancelled.</returns>
    [RelayCommand]
    private Task DeleteAsync() => _owner.DeletePresetAsync(this);

    /// <summary>
    /// Tells whether the preset can be applied.
    /// </summary>
    /// <returns><see langword="true"/> when the photo can be edited.</returns>
    private bool _CanApply() => _owner.IsEditable;

    /// <summary>
    /// Tells whether the preset can take the adjustments of the photo.
    /// </summary>
    /// <returns><see langword="true"/> when the preset is not built in and the photo has adjustments.</returns>
    private bool _CanUpdate() => !IsBuiltIn && _owner.HasAdjustments;
}
