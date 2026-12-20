using System.Buffers.Binary;
using ImageMagick;

namespace Sorter.Data;

/// <summary>
/// Rotates photos by 90 degrees in their files without losing quality: a JPEG only gets its EXIF orientation
/// changed, lossless formats are written again with rotated pixels. The modification time is kept,
/// because files are filtered and sorted by it.
/// </summary>
public class ImageRotator
{
    private const ushort OrientationTag = 0x0112;
    private static readonly string[] s_jpegExtensions = ["jpg", "jpeg", "jfif", "jpe"];
    private static readonly string[] s_rewrittenExtensions = ["png", "bmp", "tif", "tiff", "gif", "webp"];
    private static readonly string[] s_heifExtensions = ["heic", "heif", "hif", "avif"];
    // the EXIF orientation after a turn, indexed by the current one minus 1;
    // 1, 6, 3, 8 turn the photo by 0, 90, 180 and 270 degrees, 2, 7, 4, 5 do the same after mirroring it
    private static readonly ushort[] s_clockwise = [6, 7, 8, 5, 2, 3, 4, 1];
    private static readonly ushort[] s_counterclockwise = [8, 5, 6, 7, 4, 1, 2, 3];

    private readonly ILogger<ImageRotator> _logger;

    public ImageRotator(ILogger<ImageRotator> logger)
    {
        MagickThumbnailGenerator.EnsureInitialized();
        _logger = logger;
    }

    /// <summary>Why the file can't be rotated, or null when it can. GIF and WebP files are read for it.</summary>
    public string? GetBlockReason(string physicalPath, string extension)
    {
        string normalized = extension.ToLowerInvariant();
        if (s_jpegExtensions.Contains(normalized)) return null;
        // HEIF keeps the rotation in the container, writing it again would encode the pixels with a loss
        if (s_heifExtensions.Contains(normalized)) return "Rotating HEIF and AVIF photos would lose quality";
        if (!s_rewrittenExtensions.Contains(normalized)) return $"Rotating .{normalized} files isn't supported";
        try
        {
            if (normalized == "gif" && CountGifFrames(physicalPath) > 1) return "Rotating animated GIFs isn't supported";
            if (normalized == "webp")
            {
                var (animated, lossless) = ReadWebPKind(physicalPath);
                if (animated) return "Rotating animated WebP files isn't supported";
                if (!lossless) return "Rotating lossy WebP files would lose quality";
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or MagickException or InvalidDataException)
        {
            return "The file can't be read";
        }
        return null;
    }

    public void Rotate(string physicalPath, string extension, bool clockwise)
    {
        if (GetBlockReason(physicalPath, extension) is string reason) throw new InvalidOperationException(reason);
        DateTime modified = System.IO.File.GetLastWriteTimeUtc(physicalPath);
        if (s_jpegExtensions.Contains(extension.ToLowerInvariant())) RotateJpeg(physicalPath, clockwise);
        else RewriteRotated(physicalPath, clockwise, extension.Equals("webp", StringComparison.OrdinalIgnoreCase));
        System.IO.File.SetLastWriteTimeUtc(physicalPath, modified);
        _logger.LogInformation("File {FileNameExt} rotated {Direction}", Path.GetFileName(physicalPath), clockwise ? "clockwise" : "counterclockwise");
    }

    private static ushort NextOrientation(int current, bool clockwise) =>
        (clockwise ? s_clockwise : s_counterclockwise)[current is >= 1 and <= 8 ? current - 1 : 0];

    private void RotateJpeg(string physicalPath, bool clockwise)
    {
        JpegExif exif;
        using (var stream = new FileStream(physicalPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            exif = FindExif(stream);
        }
        if (exif.Tiff == null)
        {
            InsertExif(physicalPath, exif.InsertAt, NextOrientation(1, clockwise));
            return;
        }
        int? valueOffset = FindOrientationValue(exif.Tiff, out bool bigEndian);
        if (valueOffset == null)
        {
            // adding a tag to an existing EXIF would move the offsets inside it, including maker notes
            _logger.LogInformation("{FileNameExt} has EXIF without the orientation, its pixels are rotated", Path.GetFileName(physicalPath));
            RewriteRotated(physicalPath, clockwise, false);
            return;
        }
        var value = exif.Tiff.AsSpan(valueOffset.Value, 2);
        int current = bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(value) : BinaryPrimitives.ReadUInt16LittleEndian(value);
        byte[] next = new byte[2];
        if (bigEndian) BinaryPrimitives.WriteUInt16BigEndian(next, NextOrientation(current, clockwise));
        else BinaryPrimitives.WriteUInt16LittleEndian(next, NextOrientation(current, clockwise));
        using var output = new FileStream(physicalPath, FileMode.Open, FileAccess.Write, FileShare.Read);
        output.Position = exif.TiffOffset + valueOffset.Value;
        output.Write(next);
    }

    /// <param name="Tiff">Content of the EXIF segment after its "Exif" header, null when the file has none.</param>
    /// <param name="TiffOffset">Position of Tiff in the file.</param>
    /// <param name="InsertAt">Where a new EXIF segment goes: after the start of the image and a JFIF header.</param>
    private sealed record JpegExif(byte[]? Tiff, long TiffOffset, long InsertAt);

    private static JpegExif FindExif(Stream stream)
    {
        if (stream.ReadByte() != 0xFF || stream.ReadByte() != 0xD8) throw new InvalidDataException("Not a JPEG file");
        long insertAt = 2;
        bool leadingJfif = true;
        Span<byte> lengthBytes = stackalloc byte[2];
        while (true)
        {
            if (stream.ReadByte() != 0xFF) throw new InvalidDataException("Damaged JPEG file");
            int marker;
            do marker = stream.ReadByte(); while (marker == 0xFF);
            if (marker < 0) throw new InvalidDataException("Damaged JPEG file");
            // start of scan or end of image, metadata comes only before them
            if (marker is 0xDA or 0xD9) return new JpegExif(null, 0, insertAt);
            if (marker is >= 0xD0 and <= 0xD7 or 0x01) continue;
            stream.ReadExactly(lengthBytes);
            int length = BinaryPrimitives.ReadUInt16BigEndian(lengthBytes) - 2;
            if (length < 0) throw new InvalidDataException("Damaged JPEG file");
            long dataStart = stream.Position;
            if (marker == 0xE1 && length >= 6)
            {
                byte[] header = new byte[6];
                stream.ReadExactly(header);
                if (header.AsSpan().SequenceEqual("Exif\0\0"u8))
                {
                    byte[] tiff = new byte[length - 6];
                    stream.ReadExactly(tiff);
                    return new JpegExif(tiff, dataStart + 6, insertAt);
                }
            }
            if (leadingJfif && marker == 0xE0) insertAt = dataStart + length;
            else leadingJfif = false;
            stream.Position = dataStart + length;
        }
    }

    /// <summary>Offset of the orientation value in the TIFF structure, null when IFD0 has no valid orientation tag.</summary>
    private static int? FindOrientationValue(byte[] tiff, out bool bigEndian)
    {
        bigEndian = false;
        if (tiff.Length < 8) return null;
        if (tiff[0] == 'M' && tiff[1] == 'M') bigEndian = true;
        else if (tiff[0] != 'I' || tiff[1] != 'I') return null;
        bool be = bigEndian;
        ushort Read16(int offset) => be ? BinaryPrimitives.ReadUInt16BigEndian(tiff.AsSpan(offset)) : BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(offset));
        uint Read32(int offset) => be ? BinaryPrimitives.ReadUInt32BigEndian(tiff.AsSpan(offset)) : BinaryPrimitives.ReadUInt32LittleEndian(tiff.AsSpan(offset));
        if (Read16(2) != 42) return null;
        uint ifd = Read32(4);
        if (ifd > tiff.Length - 2) return null;
        int count = Read16((int)ifd);
        for (int i = 0; i < count; i++)
        {
            int entry = (int)ifd + 2 + i * 12;
            if (entry > tiff.Length - 12) return null;
            if (Read16(entry) != OrientationTag) continue;
            // SHORT, one value, stored in the entry itself
            return Read16(entry + 2) == 3 && Read32(entry + 4) == 1 ? entry + 8 : null;
        }
        return null;
    }

    private static void InsertExif(string physicalPath, long insertAt, ushort orientation)
    {
        // TIFF header, IFD0 with the orientation as its only entry, no next IFD
        byte[] tiff = [(byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, (byte)(orientation >> 8), (byte)orientation, 0, 0, 0, 0, 0, 0];
        byte[] segmentHeader = [0xFF, 0xE1, 0, (byte)(2 + 6 + tiff.Length), .. "Exif\0\0"u8];
        byte[] content = System.IO.File.ReadAllBytes(physicalPath);
        ReplaceFile(physicalPath, temp =>
        {
            using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write);
            output.Write(content, 0, (int)insertAt);
            output.Write(segmentHeader);
            output.Write(tiff);
            output.Write(content, (int)insertAt, content.Length - (int)insertAt);
        });
    }

    private static void RewriteRotated(string physicalPath, bool clockwise, bool lossless)
    {
        using var images = new MagickImageCollection(physicalPath);
        MagickFormat format = images[0].Format;
        foreach (var image in images)
        {
            // the pixels are rotated as they're shown, an orientation tag is applied first and cleared
            image.AutoOrient();
            image.Rotate(clockwise ? 90 : -90);
            var exif = image.GetExifProfile();
            if (exif != null)
            {
                exif.SetValue(ExifTag.Orientation, (ushort)1);
                image.SetProfile(exif);
            }
            if (lossless)
            {
                image.Settings.SetDefine(MagickFormat.WebP, "lossless", true);
                // keeps the colors of fully transparent pixels too
                image.Settings.SetDefine(MagickFormat.WebP, "exact", true);
            }
        }
        ReplaceFile(physicalPath, temp => images.Write(temp, format));
    }

    /// <summary>Writes the new content next to the file and swaps it in, so a failure never leaves a half-written photo.</summary>
    private static void ReplaceFile(string physicalPath, Action<string> write)
    {
        string temp = Path.Combine(Path.GetDirectoryName(physicalPath)!, $".{Path.GetFileName(physicalPath)}.{Path.GetRandomFileName()}.tmp");
        try
        {
            write(temp);
            if (OperatingSystem.IsWindows()) System.IO.File.SetCreationTimeUtc(temp, System.IO.File.GetCreationTimeUtc(physicalPath));
            else System.IO.File.SetUnixFileMode(temp, System.IO.File.GetUnixFileMode(physicalPath));
            System.IO.File.Move(temp, physicalPath, overwrite: true);
        }
        catch
        {
            try { System.IO.File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    private static int CountGifFrames(string physicalPath)
    {
        using var images = new MagickImageCollection();
        images.Ping(physicalPath);
        return images.Count;
    }

    private static (bool Animated, bool Lossless) ReadWebPKind(string physicalPath)
    {
        using var stream = new FileStream(physicalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        Span<byte> header = stackalloc byte[12];
        stream.ReadExactly(header);
        if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..].SequenceEqual("WEBP"u8)) throw new InvalidDataException("Not a WebP file");
        bool animated = false;
        Span<byte> chunk = stackalloc byte[9];
        // the first image chunk tells the compression, an extended file has flags and the alpha channel before it
        while (stream.ReadAtLeast(chunk[..8], 8, throwOnEndOfStream: false) == 8)
        {
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..8]);
            if (chunk[..4].SequenceEqual("VP8L"u8)) return (animated, true);
            if (chunk[..4].SequenceEqual("VP8 "u8)) return (animated, false);
            if (chunk[..4].SequenceEqual("ANIM"u8)) return (true, false);
            if (chunk[..4].SequenceEqual("VP8X"u8))
            {
                if (size < 1) throw new InvalidDataException("Damaged WebP file");
                stream.ReadExactly(chunk[8..9]);
                animated = (chunk[8] & 0x02) != 0;
                if (animated) return (true, false);
                stream.Position += size - 1 + (size & 1);
            }
            else stream.Position += size + (size & 1);
        }
        throw new InvalidDataException("Damaged WebP file");
    }
}
