using PlexInk.Core.Common;

namespace PlexInk.Core.Media;

public sealed record CleanImage(byte[] Content, string ContentType, string Extension);

/// <summary>
/// Accepts only JPEG, PNG and WebP (checked by magic bytes, never by the client's content type) and strips embedded
/// metadata (EXIF/GPS, XMP, comments, text chunks). The browser already re-encodes uploads; this is the server-side guard.
/// </summary>
public static class ImageSanitizer
{
    public static CleanImage Clean(byte[] data, long maxBytes)
    {
        if (data.Length == 0 || data.Length > maxBytes)
        {
            throw AppException.Validation("file", $"Images must be smaller than {maxBytes / (1024 * 1024)} MB.");
        }

        if (data.Length > 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            return new CleanImage(StripJpeg(data), "image/jpeg", "jpg");
        }

        if (data.Length > 8 && data.AsSpan(0, 8).SequenceEqual(PngSignature))
        {
            return new CleanImage(StripPng(data), "image/png", "png");
        }

        if (data.Length > 12 && data.AsSpan(0, 4).SequenceEqual("RIFF"u8) && data.AsSpan(8, 4).SequenceEqual("WEBP"u8))
        {
            return new CleanImage(StripWebp(data), "image/webp", "webp");
        }

        throw AppException.Validation("file", "Use a JPEG, PNG or WebP image.");
    }

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Drops APP1–APP15 and COM segments (EXIF, XMP, ICC kept out too); keeps APP0 (JFIF) and image data.</summary>
    internal static byte[] StripJpeg(byte[] data)
    {
        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 2);
        var i = 2;
        while (i + 4 <= data.Length)
        {
            if (data[i] != 0xFF)
            {
                throw Invalid();
            }

            var marker = data[i + 1];
            if (marker == 0xFF)
            {
                i++;
                continue;
            }

            if (marker == 0xDA)
            {
                // Start of scan: the rest is entropy-coded data up to EOI.
                output.Write(data, i, data.Length - i);
                return output.ToArray();
            }

            if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7))
            {
                output.Write(data, i, 2);
                i += 2;
                continue;
            }

            var length = (data[i + 2] << 8) | data[i + 3];
            if (length < 2 || i + 2 + length > data.Length)
            {
                throw Invalid();
            }

            var drop = (marker >= 0xE1 && marker <= 0xEF) || marker == 0xFE;
            if (!drop)
            {
                output.Write(data, i, 2 + length);
            }

            i += 2 + length;
        }

        throw Invalid();
    }

    /// <summary>Drops ancillary text/time/EXIF chunks; keeps critical and rendering chunks.</summary>
    internal static byte[] StripPng(byte[] data)
    {
        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 8);
        var i = 8;
        while (i + 12 <= data.Length)
        {
            var length = (int)((uint)(data[i] << 24) | (uint)(data[i + 1] << 16) | (uint)(data[i + 2] << 8) | data[i + 3]);
            if (length < 0 || i + 12 + length > data.Length)
            {
                throw Invalid();
            }

            var type = System.Text.Encoding.ASCII.GetString(data, i + 4, 4);
            if (type is not ("tEXt" or "zTXt" or "iTXt" or "eXIf" or "tIME"))
            {
                output.Write(data, i, 12 + length);
            }

            i += 12 + length;
            if (type == "IEND")
            {
                return output.ToArray();
            }
        }

        throw Invalid();
    }

    /// <summary>Drops EXIF and XMP chunks from a WebP container and clears the matching VP8X flags.</summary>
    internal static byte[] StripWebp(byte[] data)
    {
        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 12);
        var i = 12;
        while (i + 8 <= data.Length)
        {
            var type = System.Text.Encoding.ASCII.GetString(data, i, 4);
            var size = BitConverter.ToInt32(data, i + 4);
            var padded = size + (size & 1);
            if (size < 0 || i + 8 + size > data.Length)
            {
                throw Invalid();
            }

            if (type == "VP8X" && size >= 1)
            {
                var chunk = data.AsSpan(i, Math.Min(8 + padded, data.Length - i)).ToArray();
                chunk[8] &= 0xF3; // clear the EXIF and XMP flags
                output.Write(chunk);
            }
            else if (type is not ("EXIF" or "XMP "))
            {
                output.Write(data, i, Math.Min(8 + padded, data.Length - i));
            }

            i += 8 + padded;
        }

        var result = output.ToArray();
        BitConverter.TryWriteBytes(result.AsSpan(4, 4), result.Length - 8);
        return result;
    }

    private static AppException Invalid() => AppException.Validation("file", "That image file is damaged. Try exporting it again.");
}
