using System.Globalization;
using System.Text.RegularExpressions;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.QuickTime;
using MetadataExtractor.Formats.Xmp;

namespace Sorter.Data;

/// <summary>
/// Finds when a photo or video was taken. Sources, first available wins: EXIF, XMP, QuickTime
/// (Apple creation date, then the movie header), a date in the file name, the modification date.
/// The result is the local time at the place of capture, so it compares with EXIF dates, which have
/// no time zone. Dates known only in UTC are converted to this computer's time zone.
/// </summary>
public static partial class CaptureDateReader
{
    private static readonly string[] s_xmpProperties = ["exif:DateTimeOriginal", "photoshop:DateCreated", "xmp:CreateDate"];
    // an empty movie header holds 0, which is this date
    private static readonly DateTime s_quickTimeEpoch = new(1904, 1, 1);

    public static DateTime? Read(string physicalPath, string fileName)
    {
        var info = new FileInfo(physicalPath);
        if (!info.Exists) return null;
        return FromMetadata(physicalPath) ?? FromFileName(fileName) ?? info.LastWriteTimeUtc.ToLocalTime();
    }

    internal static DateTime? FromMetadata(string physicalPath)
    {
        IReadOnlyList<MetadataExtractor.Directory> directories;
        try
        {
            using var stream = SharedFile.OpenRead(physicalPath);
            directories = ImageMetadataReader.ReadMetadata(stream, Path.GetFileName(physicalPath));
        }
        // unknown formats and damaged files throw various exceptions, the next source is used then
        catch (Exception)
        {
            return null;
        }
        return FromDirectories(directories);
    }

    internal static DateTime? FromDirectories(IReadOnlyList<MetadataExtractor.Directory> directories) =>
        FromExif(directories) ?? FromXmp(directories) ?? FromQuickTime(directories);

    private static DateTime? FromExif(IReadOnlyList<MetadataExtractor.Directory> directories)
    {
        foreach (int tag in new[] { ExifDirectoryBase.TagDateTimeOriginal, ExifDirectoryBase.TagDateTimeDigitized })
        {
            foreach (var directory in directories.OfType<ExifSubIfdDirectory>())
            {
                if (directory.TryGetDateTime(tag, out var date)) return DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
            }
        }
        return null;
    }

    private static DateTime? FromXmp(IReadOnlyList<MetadataExtractor.Directory> directories)
    {
        foreach (string property in s_xmpProperties)
        {
            foreach (var directory in directories.OfType<XmpDirectory>())
            {
                if (directory.GetXmpProperties().TryGetValue(property, out var value) && ParseXmpDate(value) is { } date) return date;
            }
        }
        return null;
    }

    private static DateTime? ParseXmpDate(string value)
    {
        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var date)) return null;
        // Z marks a UTC time, a numeric offset the local time at the place of capture
        return value.EndsWith('Z') ? date.LocalDateTime : date.DateTime;
    }

    private static DateTime? FromQuickTime(IReadOnlyList<MetadataExtractor.Directory> directories)
    {
        foreach (var directory in directories.OfType<QuickTimeMetadataHeaderDirectory>())
        {
            if (directory.TryGetDateTimeOffset(QuickTimeMetadataHeaderDirectory.TagCreationDate, out var date)) return date.DateTime;
        }
        foreach (var directory in directories.OfType<QuickTimeMovieHeaderDirectory>())
        {
            if (directory.TryGetDateTime(QuickTimeMovieHeaderDirectory.TagCreated, out var date) && date > s_quickTimeEpoch)
            {
                return DateTime.SpecifyKind(date, DateTimeKind.Utc).ToLocalTime();
            }
        }
        return null;
    }

    internal static DateTime? FromFileName(string fileName)
    {
        foreach (Match match in FileNameDate().Matches(fileName))
        {
            int Part(string name, int fallback = 0) => match.Groups[name].Success ? int.Parse(match.Groups[name].Value, CultureInfo.InvariantCulture) : fallback;
            int year = Part("y"), month = Part("mo"), day = Part("d");
            if (day > DateTime.DaysInMonth(year, month)) continue;
            return new DateTime(year, month, day, Part("h"), Part("mi"), Part("s"));
        }
        return null;
    }

    // e.g. IMG_20231014_153012, PXL_20231014_153012345, IMG-20231014-WA0003, Screenshot_2023-10-14-15-30-12, 2023-10-14 15.30.12
    [GeneratedRegex(@"(?<!\d)(?<y>(?:19|20)\d{2})(?<sep>[-_.]?)(?<mo>0[1-9]|1[0-2])\k<sep>(?<d>0[1-9]|[12]\d|3[01])(?:[-_ T.]?(?<h>[01]\d|2[0-3])[-_.:]?(?<mi>[0-5]\d)[-_.:]?(?<s>[0-5]\d)|(?!\d))")]
    private static partial Regex FileNameDate();
}
