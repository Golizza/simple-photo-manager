namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// A memory card: a removable drive that has a DCIM folder at its root.
/// </summary>
/// <param name="RootPath">The root folder of the drive, for example <c>E:\</c>.</param>
/// <param name="Label">The volume label given to the drive; empty when the drive has none.</param>
public sealed record RemovableVolume(string RootPath, string Label);
