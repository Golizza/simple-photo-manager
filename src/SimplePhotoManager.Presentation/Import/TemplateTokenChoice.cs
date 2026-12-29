using CommunityToolkit.Mvvm.Input;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// One button of the "Thêm ô" panel of a template level, such as <c>{năm}</c> or the text <c>"-"</c>.
/// </summary>
public sealed class TemplateTokenChoice
{
    /// <summary>
    /// Creates a choice that adds one field or piece of text to a level.
    /// </summary>
    /// <param name="label">The text of the button.</param>
    /// <param name="command">The command that adds the field to the level.</param>
    internal TemplateTokenChoice(string label, IRelayCommand command)
    {
        Label = label;
        Command = command;
    }

    /// <summary>
    /// Gets the text of the button.
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// Gets the command that adds the field to the level.
    /// </summary>
    public IRelayCommand Command { get; }
}
