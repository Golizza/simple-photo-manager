using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// One folder of the folder tree of the viewing screen. Its subfolders are read the first time it is expanded.
/// </summary>
public sealed partial class FolderNode : ObservableObject
{
    private readonly Action<FolderNode>? _expanded;

    /// <summary>
    /// Creates a folder whose subfolders are not read yet; it holds one placeholder child so it can be expanded.
    /// </summary>
    /// <param name="path">The full path of the folder.</param>
    /// <param name="name">The name shown in the tree.</param>
    /// <param name="expanded">Called the first time the folder is expanded, to read its subfolders.</param>
    internal FolderNode(string path, string name, Action<FolderNode> expanded)
    {
        Path = path;
        Name = name;
        _expanded = expanded;
        Children.Add(new FolderNode());
    }

    /// <summary>
    /// Creates the placeholder child shown until the subfolders are read.
    /// </summary>
    private FolderNode()
    {
        Path = string.Empty;
        Name = Strings.Viewing_FolderLoading;
        IsPlaceholder = true;
    }

    /// <summary>
    /// Gets the full path of the folder; empty for the placeholder.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Gets the name shown in the tree.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the subfolders, or one placeholder until they are read.
    /// </summary>
    public ObservableCollection<FolderNode> Children { get; } = [];

    /// <summary>
    /// Gets a value indicating whether this is a drive at the top of the tree, which the tree shows with a drive icon.
    /// </summary>
    public bool IsDrive { get; internal init; }

    /// <summary>
    /// Gets a value indicating whether this is a folder below a drive, which the tree shows with a folder icon.
    /// </summary>
    public bool IsFolder => !IsDrive && !IsNetwork && !IsPlaceholder;

    /// <summary>
    /// Gets a value indicating whether this is a top of the tree on the network: a drive mapped to a NAS or a shared
    /// folder the user added. The tree shows it with a server icon instead of a drive icon.
    /// </summary>
    public bool IsNetwork { get; internal init; }

    /// <summary>
    /// Gets a value indicating whether this is a drive of the computer itself, which the tree shows with a drive icon.
    /// </summary>
    public bool IsLocalDrive => IsDrive && !IsNetwork;

    /// <summary>
    /// Gets a value indicating whether this is a shared folder the user added from
    /// <see cref="AppSettings.NetworkLocations"/>, which can be taken out of the tree again.
    /// </summary>
    public bool IsNetworkLocation { get; internal init; }

    /// <summary>
    /// Gets the short text shown after the name, such as "not reachable"; empty when there is nothing to say.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string StatusText { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether <see cref="StatusText"/> is shown.
    /// </summary>
    public bool HasStatus => StatusText.Length > 0;

    /// <summary>
    /// Gets or sets a value indicating whether the subfolders are shown.
    /// </summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>
    /// Gets a value indicating whether this is the placeholder shown while subfolders are read.
    /// </summary>
    internal bool IsPlaceholder { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the subfolders were asked for already.
    /// </summary>
    internal bool ChildrenRequested { get; set; }

    /// <summary>
    /// Puts back the placeholder child and folds the folder, so expanding it again reads its subfolders again.
    /// </summary>
    internal void ResetChildren()
    {
        ChildrenRequested = false;
        Children.Clear();
        Children.Add(new FolderNode());
        IsExpanded = false;
    }

    /// <summary>
    /// Reads the subfolders the first time the folder is expanded.
    /// </summary>
    /// <param name="value">The new expanded state.</param>
    partial void OnIsExpandedChanged(bool value)
    {
        if (value && !ChildrenRequested && _expanded is not null)
        {
            ChildrenRequested = true;
            _expanded(this);
        }
    }
}
