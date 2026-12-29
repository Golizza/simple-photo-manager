using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Common;

/// <summary>
/// Stand-in for operating systems that have no text size setting.
/// </summary>
internal sealed class EmptySystemTextScale : ISystemTextScale
{
    /// <inheritdoc/>
    /// <remarks>Always 1.0, so the text keeps its normal size.</remarks>
    public double Factor => 1.0;
}
