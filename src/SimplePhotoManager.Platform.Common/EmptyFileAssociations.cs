using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <summary>
/// Stand-in for operating systems where the app does not register itself yet: it writes nothing.
/// </summary>
internal sealed class EmptyFileAssociations : IFileAssociations
{
    /// <inheritdoc/>
    /// <remarks>Does nothing.</remarks>
    public void Register()
    {
    }

    /// <inheritdoc/>
    /// <remarks>Does nothing.</remarks>
    public void Unregister()
    {
    }
}
