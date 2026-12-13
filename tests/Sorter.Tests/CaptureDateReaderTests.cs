using System.Text;
using ImageMagick;
using Sorter.Data;

namespace Sorter.Tests;

public class CaptureDateReaderTests : IDisposable
{
    private readonly TempDirectory _root = new();
    private static readonly DateTime s_modified = new(2020, 5, 6, 7, 8, 9, DateTimeKind.Utc);

    static CaptureDateReaderTests() => MagickThumbnailGenerator.EnsureInitialized();

    public void Dispose() => _root.Dispose();

    private static DateTime? Read(string path) => CaptureDateReader.Read(path, Path.GetFileName(path));

    private string CreateJpeg(string name, string? exifOriginal = null, string? exifDigitized = null, string? xmp = null)
    {
        string path = _root.Combine(name);
        using var image = new MagickImage(new byte[8 * 8 * 3], new PixelReadSettings(8, 8, StorageType.Char, PixelMapping.RGB));
        if (exifOriginal != null || exifDigitized != null)
        {
            var exif = new ExifProfile();
            if (exifOriginal != null) exif.SetValue(ExifTag.DateTimeOriginal, exifOriginal);
            if (exifDigitized != null) exif.SetValue(ExifTag.DateTimeDigitized, exifDigitized);
            image.SetProfile(exif);
        }
        if (xmp != null) image.SetProfile(new XmpProfile(Encoding.UTF8.GetBytes(Xmp(xmp))));
        image.Write(path, MagickFormat.Jpeg);
        System.IO.File.SetLastWriteTimeUtc(path, s_modified);
        return path;
    }

    private static string Xmp(string attributes) =>
        "<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>" +
        "<rdf:Description rdf:about='' xmlns:photoshop='http://ns.adobe.com/photoshop/1.0/' xmlns:xmp='http://ns.adobe.com/xap/1.0/' " +
        $"xmlns:exif='http://ns.adobe.com/exif/1.0/' {attributes}/></rdf:RDF></x:xmpmeta>";

    private string CopyTestData(string fileName, string? newName = null)
    {
        string path = _root.Combine(newName ?? fileName);
        System.IO.File.Copy(TestImages.TestDataPath(fileName), path);
        System.IO.File.SetLastWriteTimeUtc(path, s_modified);
        return path;
    }

    [Fact]
    public void Exif_DateTimeOriginalWinsOverEveryOtherSource()
    {
        string path = CreateJpeg("IMG_20190101_101010.jpg", exifOriginal: "2023:10:14 15:30:12", exifDigitized: "2023:10:15 00:00:00",
            xmp: "photoshop:DateCreated='2022-01-02T03:04:05+01:00'");

        Assert.Equal(new DateTime(2023, 10, 14, 15, 30, 12), Read(path));
    }

    [Fact]
    public void Exif_DigitizedIsUsedWithoutOriginal()
    {
        string path = CreateJpeg("scan.jpg", exifDigitized: "2023:10:15 08:00:00");

        Assert.Equal(new DateTime(2023, 10, 15, 8, 0, 0), Read(path));
    }

    [Fact]
    public void Exif_PlaceholderDateFallsThrough()
    {
        string path = CreateJpeg("a.jpg", exifOriginal: "0000:00:00 00:00:00", xmp: "xmp:CreateDate='2021-03-04T05:06:07'");

        Assert.Equal(new DateTime(2021, 3, 4, 5, 6, 7), Read(path));
    }

    [Fact]
    public void Xmp_OffsetKeepsTheLocalTimeOfCapture()
    {
        string path = CreateJpeg("a.jpg", xmp: "photoshop:DateCreated='2022-01-02T03:04:05+09:00' xmp:CreateDate='2021-01-01T00:00:00'");

        Assert.Equal(new DateTime(2022, 1, 2, 3, 4, 5), Read(path));
    }

    [Fact]
    public void Xmp_UtcIsConvertedToLocalTime()
    {
        string path = CreateJpeg("a.jpg", xmp: "exif:DateTimeOriginal='2022-01-02T03:04:05Z'");

        Assert.Equal(new DateTime(2022, 1, 2, 3, 4, 5, DateTimeKind.Utc).ToLocalTime(), Read(path));
    }

    [Fact]
    public void Video_AppleCreationDateKeepsTheLocalTimeOfCapture()
    {
        // also has a movie header time 13:30:12 UTC
        string path = CopyTestData("video_apple_creationdate.mov");

        Assert.Equal(new DateTime(2023, 10, 14, 15, 30, 12), Read(path));
    }

    [Fact]
    public void Video_MovieHeaderUtcIsConvertedToLocalTime()
    {
        string path = CopyTestData("video_mvhd_creation_time.mp4");

        Assert.Equal(new DateTime(2023, 10, 14, 13, 30, 12, DateTimeKind.Utc).ToLocalTime(), Read(path));
    }

    [Fact]
    public void Video_EmptyMovieHeaderFallsBackToFileName()
    {
        string path = CopyTestData("video_no_dates.mp4", "VID_20230102_030405.mp4");

        Assert.Equal(new DateTime(2023, 1, 2, 3, 4, 5), Read(path));
    }

    [Fact]
    public void NoMetadata_FallsBackToFileNameThenModificationDate()
    {
        string named = _root.CreateFile("IMG-20231014-WA0003.jpg", "not really a jpeg");
        string unnamed = _root.CreateFile("notes.txt", "text");
        System.IO.File.SetLastWriteTimeUtc(unnamed, s_modified);

        Assert.Equal(new DateTime(2023, 10, 14), Read(named));
        Assert.Equal(s_modified.ToLocalTime(), Read(unnamed));
    }

    [Fact]
    public void MissingFile_HasNoDate()
    {
        Assert.Null(Read(_root.Combine("missing.jpg")));
    }

    [Theory]
    [InlineData("IMG_20231014_153012.jpg", 2023, 10, 14, 15, 30, 12)]
    [InlineData("PXL_20231014_153012345.MP.jpg", 2023, 10, 14, 15, 30, 12)]
    [InlineData("IMG20231014153012.jpg", 2023, 10, 14, 15, 30, 12)]
    [InlineData("Screenshot_2023-10-14-15-30-12-345_com.app.png", 2023, 10, 14, 15, 30, 12)]
    [InlineData("2023-10-14 15.30.12.jpg", 2023, 10, 14, 15, 30, 12)]
    [InlineData("signal-2023-10-14-153012.jpg", 2023, 10, 14, 15, 30, 12)]
    [InlineData("photo_2023-10-14_15-30-12.jpg", 2023, 10, 14, 15, 30, 12)]
    [InlineData("IMG-20231014-WA0003.jpg", 2023, 10, 14, 0, 0, 0)]
    [InlineData("IMG_20231014_0001.jpg", 2023, 10, 14, 0, 0, 0)]
    // the first part isn't a valid date, the second one is
    [InlineData("20230230_x_2023-02-28.jpg", 2023, 2, 28, 0, 0, 0)]
    public void FileName_DatePatterns(string name, int year, int month, int day, int hour, int minute, int second)
    {
        Assert.Equal(new DateTime(year, month, day, hour, minute, second), CaptureDateReader.FromFileName(name));
    }

    [Theory]
    [InlineData("holiday.jpg")]
    [InlineData("12345678.jpg")]
    [InlineData("120231014.jpg")]
    [InlineData("2023-10-1415.jpg")]
    [InlineData("2023-1014.jpg")]
    public void FileName_WithoutDate(string name)
    {
        Assert.Null(CaptureDateReader.FromFileName(name));
    }
}
