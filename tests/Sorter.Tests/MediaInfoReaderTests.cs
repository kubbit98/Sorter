using ImageMagick;
using Sorter.Data;
using FileType = Sorter.Data.File.FileTypeEnum;

namespace Sorter.Tests;

public class MediaInfoReaderTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private string CreatePhoto(string name, int width, int height, Action<IExifProfile>? exif = null, ushort? orientation = null)
    {
        string path = _dir.Combine(name);
        TestImages.Create(path, width, height, orientation, "jpg");
        if (exif == null) return path;
        using var image = new MagickImage(path);
        IExifProfile profile = image.GetExifProfile() ?? new ExifProfile();
        exif(profile);
        image.SetProfile(profile);
        image.Write(path);
        return path;
    }

    [Fact]
    public void Photo_HasSizeDimensionsAndModificationDate()
    {
        string path = CreatePhoto("plain.jpg", 40, 20);
        var modified = new DateTime(2024, 3, 9, 8, 15, 0, DateTimeKind.Local);
        System.IO.File.SetLastWriteTime(path, modified);

        var info = MediaInfoReader.Read(path, "plain.jpg", FileType.Photo)!;

        Assert.Equal(new FileInfo(path).Length, info.Size);
        Assert.Equal(modified, info.Modified);
        Assert.Equal((40, 20), (info.Width, info.Height));
        Assert.Null(info.Duration);
        Assert.Null(info.Camera);
        Assert.Null(info.Exposure);
        Assert.Null(info.Location);
    }

    [Fact]
    public void Photo_SizeFollowsTheOrientation()
    {
        string path = CreatePhoto("turned.jpg", 40, 20, orientation: 6);

        var info = MediaInfoReader.Read(path, "turned.jpg", FileType.Photo)!;

        Assert.Equal((20, 40), (info.Width, info.Height));
    }

    [Fact]
    public void Photo_HasCameraExposureAndLocation()
    {
        string path = CreatePhoto("camera.jpg", 40, 20, exif =>
        {
            exif.SetValue(ExifTag.Make, "Apple");
            exif.SetValue(ExifTag.Model, "iPhone 15 Pro");
            exif.SetValue(ExifTag.LensModel, "iPhone 15 Pro back camera 6.86mm f/1.78");
            exif.SetValue(ExifTag.FNumber, new Rational(178, 100));
            exif.SetValue(ExifTag.ExposureTime, new Rational(1, 120));
            exif.SetValue(ExifTag.ISOSpeedRatings, [(ushort)100]);
            exif.SetValue(ExifTag.FocalLength, new Rational(686, 100));
            exif.SetValue(ExifTag.FocalLengthIn35mmFilm, (ushort)24);
            exif.SetValue(ExifTag.DateTimeOriginal, "2026:07:12 14:03:27");
            exif.SetValue(ExifTag.GPSLatitudeRef, "N");
            exif.SetValue(ExifTag.GPSLatitude, [new Rational(54, 1), new Rational(21, 1), new Rational(712, 100)]);
            exif.SetValue(ExifTag.GPSLongitudeRef, "W");
            exif.SetValue(ExifTag.GPSLongitude, [new Rational(18, 1), new Rational(38, 1), new Rational(4776, 100)]);
        });

        var info = MediaInfoReader.Read(path, "camera.jpg", FileType.Photo)!;

        Assert.Equal("Apple iPhone 15 Pro", info.Camera);
        Assert.Equal("iPhone 15 Pro back camera 6.86mm f/1.78", info.Lens);
        Assert.Equal("f/1.8 · 1/120 s · ISO 100 · 6.9 mm (24 mm eq.)", info.Exposure);
        Assert.Equal(new DateTime(2026, 7, 12, 14, 3, 27), info.Taken);
        Assert.NotNull(info.Location);
        Assert.Equal(54.352, info.Location!.Value.Latitude, 4);
        Assert.Equal(-18.6466, info.Location.Value.Longitude, 4);
        Assert.Equal("54.35198, -18.64660", info.LocationText);
        Assert.Equal("https://www.openstreetmap.org/?mlat=54.351978&mlon=-18.6466#map=16/54.351978/-18.6466", info.MapUrl);
    }

    [Theory]
    [InlineData("Canon", "Canon EOS R6", "Canon EOS R6")]
    [InlineData("NIKON CORPORATION", "NIKON Z 6", "NIKON Z 6")]
    [InlineData("SONY", "ILCE-7M3", "SONY ILCE-7M3")]
    public void Photo_CameraDoesNotRepeatTheBrand(string make, string model, string expected)
    {
        string path = CreatePhoto("brand.jpg", 40, 20, exif =>
        {
            exif.SetValue(ExifTag.Make, make);
            exif.SetValue(ExifTag.Model, model);
        });

        Assert.Equal(expected, MediaInfoReader.Read(path, "brand.jpg", FileType.Photo)!.Camera);
    }

    [Fact]
    public void Photo_LongExposureIsInSeconds()
    {
        string path = CreatePhoto("night.jpg", 40, 20, exif => exif.SetValue(ExifTag.ExposureTime, new Rational(5, 2)));

        Assert.Equal("2.5 s", MediaInfoReader.Read(path, "night.jpg", FileType.Photo)!.Exposure);
    }

    [Fact]
    public void Photo_TakenFallsBackToTheFileNameButNotTheModificationDate()
    {
        string named = CreatePhoto("IMG_20250102_030405.jpg", 40, 20);
        string plain = CreatePhoto("holiday.jpg", 40, 20);

        Assert.Equal(new DateTime(2025, 1, 2, 3, 4, 5), MediaInfoReader.Read(named, "IMG_20250102_030405.jpg", FileType.Photo)!.Taken);
        Assert.Null(MediaInfoReader.Read(plain, "holiday.jpg", FileType.Photo)!.Taken);
    }

    [Fact]
    public void Heic_SizeIsAfterItsOwnRotation()
    {
        // stored as 1600x1200 with a 270 degree rotation, its EXIF orientation 6 must not turn it again
        var info = MediaInfoReader.Read(TestImages.TestDataPath("portrait_1200x1600_irot_exif6.heic"), "a.heic", FileType.Photo)!;

        Assert.Equal((1200, 1600), (info.Width, info.Height));
    }

    [Fact]
    public void Raw_SizeFollowsTheOrientation()
    {
        var info = MediaInfoReader.Read(TestImages.TestDataPath("portrait_300x900_orientation6.dng"), "a.dng", FileType.Photo)!;

        Assert.Equal((300, 900), (info.Width, info.Height));
        Assert.Equal("Sorter Test DNG", info.Camera);
    }

    [Fact]
    public void Video_RotatedByThePlayer_IsShownTurned()
    {
        var info = MediaInfoReader.Read(TestImages.TestDataPath("video_rotation90.mp4"), "a.mp4", FileType.Video)!;

        Assert.Equal((90, 160), (info.Width, info.Height));
        Assert.Equal(1.5, info.Duration!.Value.TotalSeconds, 1);
    }

    [Fact]
    public void Video_WebM_HasSizeAndDuration()
    {
        var info = MediaInfoReader.Read(TestImages.TestDataPath("video_vp9.webm"), "a.webm", FileType.Video)!;

        Assert.Equal((160, 90), (info.Width, info.Height));
        Assert.Equal(1.5, info.Duration!.Value.TotalSeconds, 1);
    }

    [Fact]
    public void Video_HasTheRecordingDate()
    {
        var info = MediaInfoReader.Read(TestImages.TestDataPath("video_mvhd_creation_time.mp4"), "a.mp4", FileType.Video)!;

        Assert.NotNull(info.Taken);
        Assert.Equal((16, 16), (info.Width, info.Height));
    }

    [Fact]
    public void OtherFiles_HaveOnlySizeAndModificationDate()
    {
        string path = _dir.CreateFile("notes.txt", "hello");

        var info = MediaInfoReader.Read(path, "notes.txt", FileType.Text)!;

        Assert.Equal(5, info.Size);
        Assert.Null(info.Width);
        Assert.Null(info.Taken);
        Assert.Equal("5 B", info.Summary);
    }

    [Fact]
    public void DamagedPhoto_HasOnlyFileDetails()
    {
        string path = _dir.CreateFile("broken.jpg", "not a photo");

        var info = MediaInfoReader.Read(path, "broken.jpg", FileType.Photo)!;

        Assert.Null(info.Width);
        Assert.Null(info.Camera);
    }

    [Fact]
    public void MissingFile_HasNoDetails()
    {
        Assert.Null(MediaInfoReader.Read(_dir.Combine("gone.jpg"), "gone.jpg", FileType.Photo));
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(4404019, "4.2 MB")]
    [InlineData(3221225472, "3 GB")]
    public void FormatSize_UsesBinaryUnits(long bytes, string expected)
    {
        Assert.Equal(expected, MediaInfo.FormatSize(bytes));
    }

    [Theory]
    [InlineData(0.12, "0.1 s")]
    [InlineData(42, "0:42")]
    [InlineData(605, "10:05")]
    [InlineData(3725, "1:02:05")]
    public void FormatDuration_ShowsMinutesAndSeconds(double seconds, string expected)
    {
        Assert.Equal(expected, MediaInfo.FormatDuration(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void Summary_JoinsTheAvailableParts()
    {
        var info = new MediaInfo { Size = 2048, Width = 1920, Height = 1080, Duration = TimeSpan.FromSeconds(42) };

        Assert.Equal("1920×1080 · 0:42 · 2 KB", info.Summary);
    }
}
