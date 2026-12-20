using System.Buffers.Binary;
using ImageMagick;

namespace Sorter.Data;

/// <summary>
/// Rotates photos by 90 degrees in their files without losing quality: a JPEG only gets its EXIF orientation
/// changed, lossless formats are written again with rotated pixels and their compression. Photos that couldn't
/// be written again without a loss are blocked. The modification time is kept, because files are filtered and sorted by it.
/// </summary>
public class ImageRotator
{
    private const ushort OrientationTag = 0x0112;
    private static readonly string[] s_jpegExtensions = ["jpg", "jpeg", "jfif", "jpe"];
    private static readonly string[] s_rewrittenExtensions = ["png", "bmp", "tif", "tiff", "gif", "webp"];
    private static readonly string[] s_heifExtensions = ["heic", "heif", "hif", "avif"];
    private static readonly CompressionMethod[] s_losslessCompressions =
    [
        CompressionMethod.Undefined, CompressionMethod.NoCompression, CompressionMethod.LZW, CompressionMethod.Zip,
        CompressionMethod.ZipS, CompressionMethod.RLE, CompressionMethod.Group4,
        CompressionMethod.Fax, CompressionMethod.LZMA, CompressionMethod.Zstd,
    ];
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

    /// <summary>Why the file can't be rotated, or null when it can. The file is read for it.</summary>
    public string? GetBlockReason(string physicalPath, string extension)
    {
        string normalized = extension.ToLowerInvariant();
        // HEIF keeps the rotation in the container, writing it again would encode the pixels with a loss
        if (s_heifExtensions.Contains(normalized)) return "Rotating HEIF and AVIF photos would lose quality";
        bool jpeg = s_jpegExtensions.Contains(normalized);
        if (!jpeg && !s_rewrittenExtensions.Contains(normalized)) return $"Rotating .{normalized} files isn't supported";
        try
        {
            if (jpeg) return GetJpegBlockReason(physicalPath);
            if (normalized == "webp")
            {
                var (animated, lossless) = ReadWebPKind(physicalPath);
                if (animated) return "Rotating animated WebP files isn't supported";
                if (!lossless) return "Rotating lossy WebP files would lose quality";
                return null;
            }
            using var images = new MagickImageCollection();
            images.Ping(physicalPath);
            if (normalized == "gif" && images.Count > 1) return "Rotating animated GIFs isn't supported";
            // the 8-bit build of ImageMagick would cut the extra bits off
            if (images.Any(image => image.Depth > 8)) return "Rotating photos with more than 8 bits per color would lose quality";
            if (images.Any(image => !s_losslessCompressions.Contains(image.Compression))) return "Rotating photos with lossy compression would lose quality";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or MagickException or InvalidDataException)
        {
            return "The file can't be read";
        }
        return null;
    }

    private static string? GetJpegBlockReason(string physicalPath)
    {
        JpegExif exif;
        using (var stream = new FileStream(physicalPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            exif = FindExif(stream);
        }
        if (exif.Tiff == null) return null;
        if (ReadIfd0(exif.Tiff) is not Ifd0 ifd) return "The photo's EXIF is damaged";
        if (!HasInlineOrientation(exif.Tiff, ifd) && SegmentLength(AppendIfd0(exif.Tiff, ifd, 1)) > ushort.MaxValue)
            return "The photo's EXIF has no room for the orientation";
        return null;
    }

    public void Rotate(string physicalPath, string extension, bool clockwise)
    {
        if (GetBlockReason(physicalPath, extension) is string reason) throw new InvalidOperationException(reason);
        DateTime modified = System.IO.File.GetLastWriteTimeUtc(physicalPath);
        if (s_jpegExtensions.Contains(extension.ToLowerInvariant())) RotateJpeg(physicalPath, clockwise);
        else RewriteRotated(physicalPath, clockwise);
        System.IO.File.SetLastWriteTimeUtc(physicalPath, modified);
        _logger.LogInformation("File {FileNameExt} rotated {Direction}", Path.GetFileName(physicalPath), clockwise ? "clockwise" : "counterclockwise");
    }

    private static ushort NextOrientation(int current, bool clockwise) =>
        (clockwise ? s_clockwise : s_counterclockwise)[current is >= 1 and <= 8 ? current - 1 : 0];

    private static void RotateJpeg(string physicalPath, bool clockwise)
    {
        JpegExif exif;
        using (var stream = new FileStream(physicalPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            exif = FindExif(stream);
        }
        if (exif.Tiff == null)
        {
            // TIFF header, IFD0 with the orientation as its only entry, no next IFD
            byte[] tiff = [(byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, .. OrientationEntry(NextOrientation(1, clockwise), true), 0, 0, 0, 0];
            ReplaceSegment(physicalPath, exif.InsertAt, exif.InsertAt, tiff);
            return;
        }
        var ifd = ReadIfd0(exif.Tiff) ?? throw new InvalidDataException("Damaged EXIF");
        if (HasInlineOrientation(exif.Tiff, ifd))
        {
            int valueOffset = ifd.OrientationEntry!.Value + 8;
            ushort orientation = NextOrientation(ifd.Read16(exif.Tiff, valueOffset), clockwise);
            byte[] next = new byte[2];
            if (ifd.BigEndian) BinaryPrimitives.WriteUInt16BigEndian(next, orientation);
            else BinaryPrimitives.WriteUInt16LittleEndian(next, orientation);
            using var output = new FileStream(physicalPath, FileMode.Open, FileAccess.Write, FileShare.Read);
            output.Position = exif.TiffOffset + valueOffset;
            output.Write(next);
            return;
        }
        byte[] extended = AppendIfd0(exif.Tiff, ifd, NextOrientation(1, clockwise));
        if (SegmentLength(extended) > ushort.MaxValue) throw new InvalidOperationException("No room for the orientation in the EXIF");
        ReplaceSegment(physicalPath, exif.SegmentStart, exif.TiffOffset + exif.Tiff.Length, extended);
    }

    /// <param name="Tiff">Content of the EXIF segment after its "Exif" header, null when the file has none.</param>
    /// <param name="SegmentStart">Position of the EXIF segment's marker in the file.</param>
    /// <param name="TiffOffset">Position of Tiff in the file.</param>
    /// <param name="InsertAt">Where a new EXIF segment goes: after the start of the image and a JFIF header.</param>
    private sealed record JpegExif(byte[]? Tiff, long SegmentStart, long TiffOffset, long InsertAt);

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
            if (marker is 0xDA or 0xD9) return new JpegExif(null, 0, 0, insertAt);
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
                    return new JpegExif(tiff, dataStart - 4, dataStart + 6, insertAt);
                }
            }
            if (leadingJfif && marker == 0xE0) insertAt = dataStart + length;
            else leadingJfif = false;
            stream.Position = dataStart + length;
        }
    }

    /// <param name="Offset">Position of IFD0 in the TIFF structure.</param>
    /// <param name="OrientationEntry">Position of the orientation entry, null when IFD0 has none.</param>
    private sealed record Ifd0(bool BigEndian, int Offset, int Count, int? OrientationEntry)
    {
        public ushort Read16(byte[] tiff, int offset) =>
            BigEndian ? BinaryPrimitives.ReadUInt16BigEndian(tiff.AsSpan(offset)) : BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(offset));

        public uint Read32(byte[] tiff, int offset) =>
            BigEndian ? BinaryPrimitives.ReadUInt32BigEndian(tiff.AsSpan(offset)) : BinaryPrimitives.ReadUInt32LittleEndian(tiff.AsSpan(offset));

        public int EntriesEnd => Offset + 2 + Count * 12;
    }

    /// <summary>IFD0 of the TIFF structure, null when the structure is damaged.</summary>
    private static Ifd0? ReadIfd0(byte[] tiff)
    {
        if (tiff.Length < 8) return null;
        bool bigEndian;
        if (tiff[0] == 'M' && tiff[1] == 'M') bigEndian = true;
        else if (tiff[0] == 'I' && tiff[1] == 'I') bigEndian = false;
        else return null;
        var ifd = new Ifd0(bigEndian, 0, 0, null);
        if (ifd.Read16(tiff, 2) != 42) return null;
        uint offset = ifd.Read32(tiff, 4);
        if (offset < 8 || offset > tiff.Length - 2) return null;
        ifd = ifd with { Offset = (int)offset, Count = ifd.Read16(tiff, (int)offset) };
        if (ifd.EntriesEnd > tiff.Length) return null;
        for (int i = 0; i < ifd.Count; i++)
        {
            int entry = ifd.Offset + 2 + i * 12;
            if (ifd.Read16(tiff, entry) == OrientationTag) return ifd with { OrientationEntry = entry };
        }
        return ifd;
    }

    // SHORT, one value, stored in the entry itself
    private static bool HasInlineOrientation(byte[] tiff, Ifd0 ifd) =>
        ifd.OrientationEntry is int entry && ifd.Read16(tiff, entry + 2) == 3 && ifd.Read32(tiff, entry + 4) == 1;

    private static byte[] OrientationEntry(ushort orientation, bool bigEndian)
    {
        byte[] entry = new byte[12];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(entry, OrientationTag);
            BinaryPrimitives.WriteUInt16BigEndian(entry.AsSpan(2), 3);
            BinaryPrimitives.WriteUInt32BigEndian(entry.AsSpan(4), 1);
            BinaryPrimitives.WriteUInt16BigEndian(entry.AsSpan(8), orientation);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(entry, OrientationTag);
            BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(2), 3);
            BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(4), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(8), orientation);
        }
        return entry;
    }

    /// <summary>
    /// The TIFF structure with a copy of IFD0 that has the orientation, added at its end. Inserting the entry in place
    /// would move the data after it, while offsets in the EXIF, including maker notes, point at that data.
    /// </summary>
    private static byte[] AppendIfd0(byte[] tiff, Ifd0 ifd, ushort orientation)
    {
        var entries = new List<byte[]>();
        for (int i = 0; i < ifd.Count; i++)
        {
            int entry = ifd.Offset + 2 + i * 12;
            // an orientation of a wrong type is replaced
            if (entry != ifd.OrientationEntry) entries.Add(tiff[entry..(entry + 12)]);
        }
        byte[] added = OrientationEntry(orientation, ifd.BigEndian);
        int position = entries.FindIndex(e => ifd.Read16(e, 0) > OrientationTag);
        entries.Insert(position < 0 ? entries.Count : position, added);

        // an IFD starts at an even offset
        int newOffset = tiff.Length + (tiff.Length & 1);
        byte[] result = new byte[newOffset + 2 + entries.Count * 12 + 4];
        tiff.CopyTo(result, 0);
        byte[] count = new byte[2];
        byte[] pointer = new byte[4];
        if (ifd.BigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(count, (ushort)entries.Count);
            BinaryPrimitives.WriteUInt32BigEndian(pointer, (uint)newOffset);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(count, (ushort)entries.Count);
            BinaryPrimitives.WriteUInt32LittleEndian(pointer, (uint)newOffset);
        }
        pointer.CopyTo(result, 4);
        count.CopyTo(result, newOffset);
        for (int i = 0; i < entries.Count; i++) entries[i].CopyTo(result, newOffset + 2 + i * 12);
        // the link to IFD1 with the thumbnail, absent in a cut short IFD
        if (ifd.EntriesEnd + 4 <= tiff.Length) tiff.AsSpan(ifd.EntriesEnd, 4).CopyTo(result.AsSpan(newOffset + 2 + entries.Count * 12));
        return result;
    }

    // the length field counts itself and the "Exif" header
    private static int SegmentLength(byte[] tiff) => 2 + 6 + tiff.Length;

    /// <summary>Puts an EXIF segment with the given TIFF structure in place of the bytes from start to end.</summary>
    private static void ReplaceSegment(string physicalPath, long start, long end, byte[] tiff)
    {
        int length = SegmentLength(tiff);
        byte[] segmentHeader = [0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. "Exif\0\0"u8];
        byte[] content = System.IO.File.ReadAllBytes(physicalPath);
        ReplaceFile(physicalPath, temp =>
        {
            using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write);
            output.Write(content, 0, (int)start);
            output.Write(segmentHeader);
            output.Write(tiff);
            output.Write(content, (int)end, content.Length - (int)end);
        });
    }

    private static void RewriteRotated(string physicalPath, bool clockwise)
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
            // without it a file is written uncompressed or, like a TIFF, with the default compression
            image.Settings.Compression = image.Compression;
            if (format == MagickFormat.WebP)
            {
                image.Settings.SetDefine(MagickFormat.WebP, "lossless", true);
                // keeps the colors of fully transparent pixels too
                image.Settings.SetDefine(MagickFormat.WebP, "exact", true);
            }
            // a BMP3 drops its alpha channel without it
            if (format == MagickFormat.Bmp3 && image.HasAlpha) image.Settings.SetDefine("bmp3:alpha", "true");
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
