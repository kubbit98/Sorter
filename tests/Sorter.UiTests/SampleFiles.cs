using ImageMagick;

namespace Sorter.UiTests;

/// <summary>
/// Files every test starts with, shown in this order. The photos are red on the left and blue on the right,
/// so a test can tell which way a photo is turned.
/// </summary>
public static class SampleFiles
{
    /// <summary>JPEG with camera EXIF and GPS, without an orientation tag.</summary>
    public const string Photo = "01_beach.jpg";
    public const string SmallPhoto = "02_sunset.png";
    /// <summary>A 90x160 phone video, 1.5 s long.</summary>
    public const string Video = "03_clip.mp4";

    public static readonly string[] DestinationFolders = ["A", "B", "C"];

    public static void Write(string directory)
    {
        using (var photo = CreateImage(1200, 800))
        {
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Make, "Canon");
            exif.SetValue(ExifTag.Model, "Canon EOS R6");
            exif.SetValue(ExifTag.LensModel, "RF24-105mm F4 L IS USM");
            exif.SetValue(ExifTag.FNumber, new Rational(4, 1));
            exif.SetValue(ExifTag.ExposureTime, new Rational(1, 250));
            exif.SetValue(ExifTag.ISOSpeedRatings, [(ushort)200]);
            exif.SetValue(ExifTag.FocalLength, new Rational(50, 1));
            exif.SetValue(ExifTag.DateTimeOriginal, "2026:07:12 10:15:00");
            // 54.34853 N, 18.65328 E (Gdańsk)
            exif.SetValue(ExifTag.GPSLatitudeRef, "N");
            exif.SetValue(ExifTag.GPSLatitude, [new Rational(54, 1), new Rational(20, 1), new Rational(5470800, 100000)]);
            exif.SetValue(ExifTag.GPSLongitudeRef, "E");
            exif.SetValue(ExifTag.GPSLongitude, [new Rational(18, 1), new Rational(39, 1), new Rational(1180800, 100000)]);
            photo.SetProfile(exif);
            photo.Quality = 90;
            photo.Write(Path.Combine(directory, Photo), MagickFormat.Jpeg);
        }
        using (var small = CreateImage(640, 480)) small.Write(Path.Combine(directory, SmallPhoto), MagickFormat.Png);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "TestData", "video_rotation90.mp4"), Path.Combine(directory, Video));
    }

    // made from raw pixels, ImageMagick's built-in color images may be blocked by its security policy
    private static MagickImage CreateImage(uint width, uint height)
    {
        byte[] pixels = new byte[width * height * 3];
        for (uint i = 0; i < width * height; i++)
        {
            byte[] color = i % width < width / 2 ? [255, 0, 0] : [0, 0, 255];
            color.CopyTo(pixels, i * 3);
        }
        return new MagickImage(pixels, new PixelReadSettings(width, height, StorageType.Char, PixelMapping.RGB));
    }
}
