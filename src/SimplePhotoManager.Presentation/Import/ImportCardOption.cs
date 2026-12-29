using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// An inserted memory card that the user can choose as the import source.
/// </summary>
public sealed partial class ImportCardOption : ObservableObject
{
    /// <summary>
    /// Creates the option of one card.
    /// </summary>
    /// <param name="label">The text of the button, for example "Thẻ nhớ NIKON (E:)".</param>
    /// <param name="rootPath">The root folder of the card.</param>
    /// <param name="selectCommand">The command that makes this card the source.</param>
    internal ImportCardOption(string label, string rootPath, IRelayCommand selectCommand)
    {
        Label = label;
        RootPath = rootPath;
        SelectCommand = selectCommand;
    }

    /// <summary>
    /// Gets the text of the button.
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// Gets the root folder of the card.
    /// </summary>
    public string RootPath { get; }

    /// <summary>
    /// Gets the command that makes this card the source.
    /// </summary>
    public IRelayCommand SelectCommand { get; }

    /// <summary>
    /// Gets the tooltip of the button, which also says why it is disabled.
    /// </summary>
    [ObservableProperty]
    public partial string Hint { get; internal set; } = string.Empty;
}
