using System.Globalization;
using System.Text.RegularExpressions;
using ImageMagick;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Mkv;
using MetadataExtractor.Formats.QuickTime;

namespace Sorter.Data;

/// <summary>
/// Reads the details shown for the current file. Only headers are read, so it's quick even for large videos;
/// a damaged or unknown file just has fewer details.
/// </summary>
public static partial class MediaInfoReader
{
    public static MediaInfo? Read(string physicalPath, string fileName, File.FileTypeEnum type)
    {
        var file = new FileInfo(physicalPath);
        if (!file.Exists) return null;
        var info = new MediaInfo { Size = file.Length, Modified = file.LastWriteTime };
        if (type is not (File.FileTypeEnum.Photo or File.FileTypeEnum.Video or File.FileTypeEnum.Audio)) return info;

        IReadOnlyList<MetadataExtractor.Directory> directories;
        try
        {
            // the file may be moved while it's read, the shown file is read in the background
            using var stream = SharedFile.OpenRead(physicalPath);
            directories = ImageMetadataReader.ReadMetadata(stream, fileName);
        }
        // unknown formats and damaged files throw various exceptions
        catch (Exception)
        {
            directories = [];
        }
        info = info with
        {
            // the modification date isn't used here, it's shown on its own line
            Taken = CaptureDateReader.FromDirectories(directories) ?? CaptureDateReader.FromFileName(fileName),
            Camera = ReadCamera(directories),
            Lens = ReadString(directories.OfType<ExifSubIfdDirectory>(), ExifDirectoryBase.TagLensModel),
            Exposure = ReadExposure(directories),
            Location = ReadLocation(directories),
        };
        var (width, height) = type == File.FileTypeEnum.Photo ? ReadPhotoSize(physicalPath) : ReadVideoSize(directories);
        return info with { Width = width, Height = height, Duration = type == File.FileTypeEnum.Photo ? null : ReadDuration(directories) };
    }

    private static (int?, int?) ReadPhotoSize(string physicalPath)
    {
        // ImageMagick knows the real size of RAW files, their EXIF often describes an embedded preview;
        // libheif applies the HEIF rotation itself and reports no orientation then
        try
        {
            MagickThumbnailGenerator.EnsureInitialized();
            using var image = new MagickImage();
            image.Ping(physicalPath);
            bool turned = image.Orientation is Orientation.LeftTop or Orientation.RightTop or Orientation.RightBottom or Orientation.LeftBottom;
            return turned ? ((int)image.Height, (int)image.Width) : ((int)image.Width, (int)image.Height);
        }
        catch (MagickException)
        {
            return (null, null);
        }
    }

    private static (int?, int?) ReadVideoSize(IReadOnlyList<MetadataExtractor.Directory> directories)
    {
        foreach (var track in directories.OfType<QuickTimeTrackHeaderDirectory>())
        {
            // audio tracks have no size
            if (!track.TryGetInt32(QuickTimeTrackHeaderDirectory.TagWidth, out int width) || width <= 0) continue;
            if (!track.TryGetInt32(QuickTimeTrackHeaderDirectory.TagHeight, out int height) || height <= 0) continue;
            // phones store a portrait video as landscape with a rotation to apply when playing
            bool turned = track.TryGetDouble(QuickTimeTrackHeaderDirectory.TagRotation, out double rotation) && Math.Abs(rotation % 180) == 90;
            return turned ? (height, width) : (width, height);
        }
        foreach (var video in directories.OfType<MkvVideoDirectory>())
        {
            if (video.TryGetInt32(MkvVideoDirectory.TagPixelWidth, out int width) && video.TryGetInt32(MkvVideoDirectory.TagPixelHeight, out int height))
                return (width, height);
        }
        return (null, null);
    }

    private static TimeSpan? ReadDuration(IReadOnlyList<MetadataExtractor.Directory> directories)
    {
        foreach (var header in directories.OfType<QuickTimeMovieHeaderDirectory>())
        {
            if (header.GetObject(QuickTimeMovieHeaderDirectory.TagDuration) is TimeSpan duration && duration > TimeSpan.Zero) return duration;
        }
        foreach (var segment in directories.OfType<MkvSegmentDirectory>())
        {
            if (segment.TryGetDouble(MkvSegmentDirectory.TagDurationSeconds, out double seconds) && seconds > 0) return TimeSpan.FromSeconds(seconds);
        }
        return null;
    }

    private static string? ReadCamera(IReadOnlyList<MetadataExtractor.Directory> directories)
    {
        string? make = ReadString(directories.OfType<ExifIfd0Directory>(), ExifDirectoryBase.TagMake)
            ?? ReadString(directories.OfType<QuickTimeMetadataHeaderDirectory>(), QuickTimeMetadataHeaderDirectory.TagMake)
            ?? ReadString(directories.OfType<QuickTimeMetadataHeaderDirectory>(), QuickTimeMetadataHeaderDirectory.TagAndroidManufacturer);
        string? model = ReadString(directories.OfType<ExifIfd0Directory>(), ExifDirectoryBase.TagModel)
            ?? ReadString(directories.OfType<QuickTimeMetadataHeaderDirectory>(), QuickTimeMetadataHeaderDirectory.TagModel)
            ?? ReadString(directories.OfType<QuickTimeMetadataHeaderDirectory>(), QuickTimeMetadataHeaderDirectory.TagAndroidModel);
        if (make == null || model == null) return model ?? make;
        // "Canon" + "Canon EOS R6", "NIKON CORPORATION" + "NIKON Z 6"
        string brand = make.Split(' ')[0];
        return model.StartsWith(brand, StringComparison.OrdinalIgnoreCase) ? model : $"{make} {model}";
    }

    private static string? ReadExposure(IReadOnlyList<MetadataExtractor.Directory> directories)
    {
        var exif = directories.OfType<ExifSubIfdDirectory>().ToList();
        var parts = new List<string>();
        if (TryGetRational(exif, ExifDirectoryBase.TagFNumber, out double aperture) && aperture > 0)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"f/{aperture:0.#}"));
        if (TryGetRational(exif, ExifDirectoryBase.TagExposureTime, out double time) && time > 0)
            parts.Add(time < 1
                ? string.Create(CultureInfo.InvariantCulture, $"1/{Math.Round(1 / time):0} s")
                : string.Create(CultureInfo.InvariantCulture, $"{time:0.#} s"));
        if (exif.FirstOrDefault(d => d.ContainsTag(ExifDirectoryBase.TagIsoEquivalent)) is { } isoDirectory
            && isoDirectory.TryGetInt32(ExifDirectoryBase.TagIsoEquivalent, out int iso) && iso > 0)
            parts.Add($"ISO {iso}");
        if (TryGetRational(exif, ExifDirectoryBase.TagFocalLength, out double focal) && focal > 0)
        {
            string text = string.Create(CultureInfo.InvariantCulture, $"{focal:0.#} mm");
            // phones and compacts have tiny real focal lengths, the full frame equivalent is the familiar one
            if (exif.FirstOrDefault(d => d.ContainsTag(ExifDirectoryBase.Tag35MMFilmEquivFocalLength)) is { } equivDirectory
                && equivDirectory.TryGetInt32(ExifDirectoryBase.Tag35MMFilmEquivFocalLength, out int equivalent)
                && equivalent > 0 && equivalent != (int)Math.Round(focal))
                text += $" ({equivalent} mm eq.)";
            parts.Add(text);
        }
        return parts.Count > 0 ? string.Join(" · ", parts) : null;
    }

    private static GeoPoint? ReadLocation(IReadOnlyList<MetadataExtractor.Directory> directories)
    {
        foreach (var gps in directories.OfType<GpsDirectory>())
        {
            if (gps.TryGetGeoLocation(out var location) && !location.IsZero) return new GeoPoint(location.Latitude, location.Longitude);
        }
        // videos from Apple devices, ISO 6709, e.g. "+54.3520+018.6466+012.000/"
        string? iso6709 = ReadString(directories.OfType<QuickTimeMetadataHeaderDirectory>(), QuickTimeMetadataHeaderDirectory.TagGpsLocation);
        if (iso6709 != null && Iso6709Regex().Match(iso6709) is { Success: true } match
            && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double latitude)
            && double.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double longitude)
            && (latitude != 0 || longitude != 0))
            return new GeoPoint(latitude, longitude);
        return null;
    }

    private static bool TryGetRational(IEnumerable<MetadataExtractor.Directory> directories, int tag, out double value)
    {
        foreach (var directory in directories)
        {
            if (directory.TryGetRational(tag, out var rational) && rational.Denominator != 0)
            {
                value = rational.ToDouble();
                return true;
            }
        }
        value = 0;
        return false;
    }

    private static string? ReadString(IEnumerable<MetadataExtractor.Directory> directories, int tag)
    {
        foreach (var directory in directories)
        {
            string? value = directory.GetString(tag)?.Trim().TrimEnd('\0');
            if (!string.IsNullOrWhiteSpace(value)) return value;
        }
        return null;
    }

    [GeneratedRegex(@"^([+-]\d+(?:\.\d+)?)([+-]\d+(?:\.\d+)?)")]
    private static partial Regex Iso6709Regex();
}
