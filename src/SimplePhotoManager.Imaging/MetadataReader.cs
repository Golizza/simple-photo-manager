using System.Globalization;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Jpeg;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Imaging;

internal sealed class MetadataReader : IMetadataReader
{
    private static readonly string[] _dateFormats =
    [
        "yyyy:MM:dd HH:mm:ss",
        "yyyy:MM:dd HH:mm:ss.FFFFFFF",
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-ddTHH:mm:ss",
        "yyyy:MM:dd HH:mm",
        "yyyy:MM:dd",
    ];

    // fileName chỉ để nhận dạng; không mở file nào ngoài stream được đưa vào.
    public PhotoMetadata Read(Stream stream, string fileName)
    {
        try
        {
            var directories = ImageMetadataReader.ReadMetadata(stream);
            return Extract(directories);
        }
        catch (Exception)
        {
            return new PhotoMetadata();
        }
    }

    private static PhotoMetadata Extract(IReadOnlyList<MetadataExtractor.Directory> directories)
    {
        var ifd0 = directories.OfType<ExifIfd0Directory>().FirstOrDefault();
        var subIfd = directories.OfType<ExifSubIfdDirectory>().FirstOrDefault();
        var jpeg = directories.OfType<JpegDirectory>().FirstOrDefault();

        return new PhotoMetadata
        {
            Make = GetText(ifd0, ExifDirectoryBase.TagMake),
            Model = GetText(ifd0, ExifDirectoryBase.TagModel),
            TakenAt = GetDate(subIfd, ExifDirectoryBase.TagDateTimeOriginal)
                ?? GetDate(subIfd, ExifDirectoryBase.TagDateTimeDigitized),
            Orientation = GetOrientation(ifd0),
            Width = GetInt(jpeg, JpegDirectory.TagImageWidth) ?? GetInt(subIfd, ExifDirectoryBase.TagExifImageWidth),
            Height = GetInt(jpeg, JpegDirectory.TagImageHeight) ?? GetInt(subIfd, ExifDirectoryBase.TagExifImageHeight),
            Lens = GetText(subIfd, ExifDirectoryBase.TagLensModel),
            FocalLengthMm = GetDouble(subIfd, ExifDirectoryBase.TagFocalLength),
            FNumber = GetDouble(subIfd, ExifDirectoryBase.TagFNumber),
            ExposureSeconds = GetDouble(subIfd, ExifDirectoryBase.TagExposureTime),
            Iso = GetInt(subIfd, ExifDirectoryBase.TagIsoEquivalent),
        };
    }

    private static string? GetText(MetadataExtractor.Directory? directory, int tag)
    {
        var text = directory?.GetString(tag)?.Trim().TrimEnd('\0').Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static int? GetInt(MetadataExtractor.Directory? directory, int tag) =>
        directory is not null && directory.TryGetInt32(tag, out var value) ? value : null;

    private static double? GetDouble(MetadataExtractor.Directory? directory, int tag)
    {
        if (directory is null || !directory.TryGetRational(tag, out var rational) || rational.Denominator == 0)
        {
            return null;
        }

        return rational.ToDouble();
    }

    private static int GetOrientation(MetadataExtractor.Directory? directory)
    {
        var value = GetInt(directory, ExifDirectoryBase.TagOrientation);
        return value is >= 1 and <= 8 ? value.Value : 1;
    }

    // Giữ đúng giờ ghi trong ảnh, Kind = Unspecified, không đổi múi giờ (REQ §4.1).
    private static DateTime? GetDate(MetadataExtractor.Directory? directory, int tag)
    {
        var text = GetText(directory, tag);
        if (text is null)
        {
            return null;
        }

        return DateTime.TryParseExact(
            text,
            _dateFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces,
            out var value)
            ? DateTime.SpecifyKind(value, DateTimeKind.Unspecified)
            : null;
    }
}
