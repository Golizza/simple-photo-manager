namespace SimplePhotoManager.SharedKernel;

/// <summary>
/// Tells how much larger than normal the user asked the text to be in the operating system.
/// </summary>
public interface ISystemTextScale
{
    /// <summary>
    /// Gets the text size factor, from 1.0 (normal) up to 2.25. It is 1.0 when the system has no such setting.
    /// </summary>
    double Factor { get; }
}
