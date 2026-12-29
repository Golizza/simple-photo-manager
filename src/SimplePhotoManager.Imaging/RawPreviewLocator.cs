namespace SimplePhotoManager.Imaging;

/// <summary>
/// Finds the JPEG previews a camera embeds in a RAW file, by looking for JPEG start markers and reading their
/// frame header, so no RAW library is needed and the raw sensor data is never decoded.
/// </summary>
internal static class RawPreviewLocator
{
    /// <summary>
    /// The largest width or height accepted for a preview; a bigger header is taken as random bytes, which also
    /// keeps a false match from asking for a huge bitmap.
    /// </summary>
    private const int _MaxEdge = 16384;

    /// <summary>
    /// Lists the JPEG streams found in a file whose frame header is an 8-bit baseline or progressive one, largest
    /// first.
    /// </summary>
    /// <param name="bytes">The whole content of the RAW file.</param>
    /// <param name="ct">Cancels the search between matches.</param>
    /// <returns>The previews found, largest area first; empty when there is none.</returns>
    public static IReadOnlyList<RawPreview> Find(ReadOnlySpan<byte> bytes, CancellationToken ct)
    {
        ReadOnlySpan<byte> startOfImage = [0xFF, 0xD8, 0xFF];
        var found = new List<RawPreview>();
        var index = 0;
        while (index < bytes.Length)
        {
            var next = bytes[index..].IndexOf(startOfImage);
            if (next < 0)
            {
                break;
            }

            ct.ThrowIfCancellationRequested();
            var offset = index + next;
            if (_TryReadSize(bytes[offset..], out var width, out var height))
            {
                found.Add(new RawPreview(offset, width, height));
            }

            // Step past the marker only: a small preview may sit inside a larger one (EXIF thumbnail).
            index = offset + 2;
        }

        // A stable order keeps the first of two previews of the same size.
        return [.. found.OrderByDescending(preview => (long)preview.Width * preview.Height)];
    }

    /// <summary>
    /// Walks the markers of a JPEG stream up to its frame header and reads the size there.
    /// </summary>
    /// <param name="jpeg">The bytes from the start marker of the stream to the end of the file.</param>
    /// <param name="width">The width of the image when found.</param>
    /// <param name="height">The height of the image when found.</param>
    /// <returns>
    /// <see langword="true"/> for an 8-bit baseline or progressive JPEG of a plausible size; <see langword="false"/>
    /// for lossless JPEG (raw sensor data), other coding modes, or bytes that only look like a start marker.
    /// </returns>
    private static bool _TryReadSize(ReadOnlySpan<byte> jpeg, out int width, out int height)
    {
        width = 0;
        height = 0;
        var position = 2;
        while (position + 4 <= jpeg.Length)
        {
            if (jpeg[position] != 0xFF)
            {
                return false;
            }

            var marker = jpeg[position + 1];
            if (marker == 0xFF)
            {
                // Fill byte before a marker.
                position++;
                continue;
            }

            position += 2;
            if (marker is 0x01 or (>= 0xD0 and <= 0xD7))
            {
                // Markers without a length.
                continue;
            }

            if (marker is 0x00 or 0xD8 or 0xD9 or 0xDA)
            {
                // Image data, a new image or the end came before any frame header.
                return false;
            }

            var length = (jpeg[position] << 8) | jpeg[position + 1];
            if (length < 2)
            {
                return false;
            }

            if (marker is 0xC0 or 0xC1 or 0xC2)
            {
                if (length < 8 || position + 7 > jpeg.Length)
                {
                    return false;
                }

                var precision = jpeg[position + 2];
                height = (jpeg[position + 3] << 8) | jpeg[position + 4];
                width = (jpeg[position + 5] << 8) | jpeg[position + 6];
                return precision == 8 && width is > 0 and <= _MaxEdge && height is > 0 and <= _MaxEdge;
            }

            if (marker is >= 0xC3 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                // Lossless, hierarchical or arithmetic frames: raw sensor data or something no viewer decodes.
                return false;
            }

            position += length;
        }

        return false;
    }
}
