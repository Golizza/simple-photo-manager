namespace SimplePhotoManager.SharedKernel;

public sealed record PhotoMetadata
{
    public string? Make { get; init; }
    public string? Model { get; init; }
    public DateTime? TakenAt { get; init; }
    public int Orientation { get; init; } = 1;
    public int? Width { get; init; }
    public int? Height { get; init; }
    public string? Lens { get; init; }
    public double? FocalLengthMm { get; init; }
    public double? FNumber { get; init; }
    public double? ExposureSeconds { get; init; }
    public int? Iso { get; init; }
}
