using SimplePhotoManager.Modules.Editing;

namespace SimplePhotoManager.Modules.Presets;

/// <summary>
/// A named set of the ten colour adjustments.
/// </summary>
/// <param name="Id">The unique identifier of the preset.</param>
/// <param name="Name">The display name of the preset.</param>
/// <param name="Settings">The adjustments the preset stores.</param>
/// <param name="BuiltIn">Whether the preset is built into the app and cannot be changed.</param>
public sealed record Preset(Guid Id, string Name, AdjustmentSettings Settings, bool BuiltIn);
