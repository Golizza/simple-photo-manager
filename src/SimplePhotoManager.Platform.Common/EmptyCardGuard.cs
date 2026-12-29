using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <summary>
/// Stand-in guard for operating systems without a real one. It blocks nothing, so a real guard is needed
/// before such a build is released (docs/architecture.md §5.3).
/// </summary>
internal sealed class EmptyCardGuard : ICardGuard
{
    /// <inheritdoc/>
    /// <remarks>Always <see langword="false"/>.</remarks>
    public bool IsOnCard(string path) => false;
}
