namespace SimplePhotoManager.Presentation;

/// <summary>
/// One line of the information panel of the photo shown alone, for example "Tiêu cự: 35 mm".
/// </summary>
/// <param name="Label">The name of the item, taken from <see cref="Strings"/>.</param>
/// <param name="Value">The value of the item, ready to show.</param>
public sealed record ViewingInfoRow(string Label, string Value);
