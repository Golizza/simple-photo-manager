namespace SimplePhotoManager.SharedKernel;

public static class FileKinds
{
    private static readonly Dictionary<string, FileKind> _byExtension = BuildMap();

    public static FileKind FromPath(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return FileKind.Unsupported;
        }

        var extension = Path.GetExtension(path);
        if (extension.Length <= 1)
        {
            return FileKind.Unsupported;
        }

        return _byExtension.TryGetValue(extension[1..], out var kind) ? kind : FileKind.Unsupported;
    }

    public static bool IsImportable(FileKind kind) =>
        kind is FileKind.Jpeg or FileKind.Heic or FileKind.Raw or FileKind.Video;

    public static bool IsViewable(FileKind kind) =>
        kind is FileKind.Jpeg or FileKind.Heic or FileKind.Raw or FileKind.OtherImage;

    private static Dictionary<string, FileKind> BuildMap()
    {
        var map = new Dictionary<string, FileKind>(StringComparer.OrdinalIgnoreCase);
        Add(map, FileKind.Jpeg, "jpg", "jpeg");
        Add(map, FileKind.Heic, "heic", "heif", "hif");
        Add(map, FileKind.Raw, "cr2", "cr3", "arw", "nef", "nrw", "raf", "orf", "rw2", "pef", "srw", "dng");
        Add(map, FileKind.Video, "mp4", "mov", "mts", "m2ts", "avi");
        Add(map, FileKind.OtherImage, "png", "webp", "gif", "bmp", "tif", "tiff");
        return map;
    }

    private static void Add(Dictionary<string, FileKind> map, FileKind kind, params string[] extensions)
    {
        foreach (var extension in extensions)
        {
            map.Add(extension, kind);
        }
    }
}
