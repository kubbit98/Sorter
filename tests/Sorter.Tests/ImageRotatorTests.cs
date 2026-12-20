using ImageMagick;
using Microsoft.Extensions.Logging.Abstractions;
using Sorter.Data;

namespace Sorter.Tests;

public class ImageRotatorTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly ImageRotator _rotator = new(NullLogger<ImageRotator>.Instance);

    public void Dispose() => _dir.Dispose();

    // 40x20, the left half red and the right half blue, so the direction of a turn can be told
    private static MagickImage CreateImage(bool green = false)
    {
        // made from raw pixels, the app's security policy doesn't allow ImageMagick's built-in color images
        byte[] pixels = new byte[40 * 20 * 3];
        for (int i = 0; i < 40 * 20; i++)
        {
            bool left = i % 40 < 20;
            byte[] color = green ? [0, 255, 0] : left ? [255, 0, 0] : [0, 0, 255];
            color.CopyTo(pixels, i * 3);
        }
        return new MagickImage(pixels, new PixelReadSettings(40, 20, StorageType.Char, PixelMapping.RGB));
    }

    private string Write(string name, MagickFormat format, Action<MagickImage>? configure = null)
    {
        string path = _dir.Combine(name);
        using var image = CreateImage();
        configure?.Invoke(image);
        image.Write(path, format);
        return path;
    }

    private string WriteJpeg(ushort? orientation)
    {
        return Write("photo.jpg", MagickFormat.Jpeg, image =>
        {
            if (orientation == null) return;
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Orientation, orientation.Value);
            image.SetProfile(exif);
            image.Orientation = (Orientation)orientation.Value;
        });
    }

    private static ushort? ReadOrientation(string path)
    {
        using var image = new MagickImage(path);
        return image.GetExifProfile()?.GetValue(ExifTag.Orientation)?.Value;
    }

    /// <summary>Size as shown and the colors at the top and bottom of the middle column.</summary>
    private static (uint Width, uint Height, IMagickColor<byte> Top, IMagickColor<byte> Bottom) Shown(string path)
    {
        using var image = new MagickImage(path);
        image.AutoOrient();
        using var pixels = image.GetPixels();
        uint x = image.Width / 2;
        return (image.Width, image.Height, pixels.GetPixel((int)x, (int)image.Height / 4).ToColor()!, pixels.GetPixel((int)x, (int)image.Height * 3 / 4).ToColor()!);
    }

    private static bool IsRed(IMagickColor<byte> c) => c.R > 200 && c.G < 60 && c.B < 60;
    private static bool IsBlue(IMagickColor<byte> c) => c.B > 200 && c.R < 60 && c.G < 60;

    [Fact]
    public void Jpeg_WithOrientation_ChangesOnlyTheTag()
    {
        string path = WriteJpeg(1);
        byte[] before = System.IO.File.ReadAllBytes(path);

        _rotator.Rotate(path, "jpg", clockwise: true);

        byte[] after = System.IO.File.ReadAllBytes(path);
        Assert.Equal(before.Length, after.Length);
        Assert.InRange(before.Zip(after).Count(p => p.First != p.Second), 1, 2);
        Assert.Equal((ushort)6, ReadOrientation(path));
        var shown = Shown(path);
        Assert.Equal((20u, 40u), (shown.Width, shown.Height));
        Assert.True(IsRed(shown.Top));
        Assert.True(IsBlue(shown.Bottom));
    }

    [Fact]
    public void Jpeg_FourTurnsRestoreTheFile()
    {
        string path = WriteJpeg(1);
        byte[] before = System.IO.File.ReadAllBytes(path);

        for (int i = 0; i < 4; i++) _rotator.Rotate(path, "JPG", clockwise: true);

        Assert.Equal(before, System.IO.File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData(1, true, 6)]
    [InlineData(6, true, 3)]
    [InlineData(3, true, 8)]
    [InlineData(8, true, 1)]
    [InlineData(1, false, 8)]
    [InlineData(6, false, 1)]
    [InlineData(2, true, 7)]
    [InlineData(7, true, 4)]
    [InlineData(4, true, 5)]
    [InlineData(5, true, 2)]
    [InlineData(2, false, 5)]
    public void Jpeg_TurnsTheOrientation(ushort current, bool clockwise, ushort expected)
    {
        string path = WriteJpeg(current);

        _rotator.Rotate(path, "jpeg", clockwise);

        Assert.Equal(expected, ReadOrientation(path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Jpeg_TurnsThePhotoAsShown(bool clockwise)
    {
        // shown already turned clockwise, so another clockwise turn puts the red half on the right
        string path = WriteJpeg(6);

        _rotator.Rotate(path, "jpg", clockwise);

        using var image = new MagickImage(path);
        image.AutoOrient();
        using var pixels = image.GetPixels();
        var left = pixels.GetPixel((int)image.Width / 4, (int)image.Height / 2).ToColor()!;
        Assert.Equal((40u, 20u), (image.Width, image.Height));
        Assert.True(clockwise ? IsBlue(left) : IsRed(left));
    }

    [Fact]
    public void Jpeg_WithoutExif_GetsAnOrientationTag()
    {
        string path = WriteJpeg(null);
        Assert.Null(ReadOrientation(path));
        long before = new FileInfo(path).Length;

        _rotator.Rotate(path, "jpg", clockwise: false);

        Assert.Equal((ushort)8, ReadOrientation(path));
        // the new segment only, the image data isn't encoded again
        Assert.Equal(before + 36, new FileInfo(path).Length);
        var shown = Shown(path);
        Assert.Equal((20u, 40u), (shown.Width, shown.Height));
        Assert.True(IsBlue(shown.Top));
    }

    private static byte[] ImageData(byte[] jpeg)
    {
        for (int i = 2; i < jpeg.Length - 1; i++)
            if (jpeg[i] == 0xFF && jpeg[i + 1] == 0xDA) return jpeg[i..];
        throw new InvalidDataException("No image data");
    }

    [Fact]
    public void Jpeg_WithExifWithoutOrientation_GetsTheTagWithoutEncodingAgain()
    {
        string path = Write("photo.jpg", MagickFormat.Jpeg, image =>
        {
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Software, "test");
            exif.SetValue(ExifTag.Model, "camera");
            exif.SetValue(ExifTag.ISOSpeedRatings, [(ushort)200]);
            exif.SetValue(ExifTag.GPSLatitude, [new Rational(54, 1), new Rational(20, 1), new Rational(0, 1)]);
            exif.SetValue(ExifTag.GPSLatitudeRef, "N");
            image.SetProfile(exif);
        });
        Assert.Null(ReadOrientation(path));
        byte[] before = System.IO.File.ReadAllBytes(path);
        Assert.Null(_rotator.GetBlockReason(path, "jpg"));

        _rotator.Rotate(path, "jpg", clockwise: true);

        Assert.Equal(ImageData(before), ImageData(System.IO.File.ReadAllBytes(path)));
        Assert.Equal((ushort)6, ReadOrientation(path));
        using (var image = new MagickImage(path))
        {
            var exif = image.GetExifProfile()!;
            Assert.Equal("test", exif.GetValue(ExifTag.Software)?.Value);
            Assert.Equal("camera", exif.GetValue(ExifTag.Model)?.Value);
            Assert.Equal([(ushort)200], exif.GetValue(ExifTag.ISOSpeedRatings)?.Value!);
            Assert.Equal("N", exif.GetValue(ExifTag.GPSLatitudeRef)?.Value);
        }
        var shown = Shown(path);
        Assert.Equal((20u, 40u), (shown.Width, shown.Height));
        Assert.True(IsRed(shown.Top));

        // the tag is there now, further turns only change it
        long length = new FileInfo(path).Length;
        _rotator.Rotate(path, "jpg", clockwise: true);
        Assert.Equal(length, new FileInfo(path).Length);
        Assert.Equal((ushort)3, ReadOrientation(path));
    }

    [Fact]
    public void Jpeg_WithDamagedExif_IsBlocked()
    {
        byte[] jpeg = System.IO.File.ReadAllBytes(WriteJpeg(null));
        byte[] segment = [0xFF, 0xE1, 0, 16, .. "Exif\0\0"u8, (byte)'X', (byte)'X', 0, 42, 0, 0, 0, 8];
        string path = _dir.Combine("damaged.jpg");
        System.IO.File.WriteAllBytes(path, [.. jpeg[..2], .. segment, .. jpeg[2..]]);
        byte[] before = System.IO.File.ReadAllBytes(path);

        Assert.Contains("damaged", _rotator.GetBlockReason(path, "jpg"));
        Assert.Throws<InvalidOperationException>(() => _rotator.Rotate(path, "jpg", clockwise: true));
        Assert.Equal(before, System.IO.File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData("png", MagickFormat.Png)]
    [InlineData("bmp", MagickFormat.Bmp)]
    [InlineData("tif", MagickFormat.Tiff)]
    [InlineData("gif", MagickFormat.Gif)]
    [InlineData("webp", MagickFormat.WebP)]
    public void LosslessFormats_AreWrittenWithRotatedPixels(string extension, MagickFormat format)
    {
        string path = Write("photo." + extension, format, image =>
        {
            if (format == MagickFormat.WebP) image.Settings.SetDefine(MagickFormat.WebP, "lossless", true);
        });
        Assert.Null(_rotator.GetBlockReason(path, extension));

        _rotator.Rotate(path, extension, clockwise: true);

        var shown = Shown(path);
        Assert.Equal((20u, 40u), (shown.Width, shown.Height));
        Assert.Equal(MagickColors.Red, shown.Top);
        Assert.Equal(MagickColors.Blue, shown.Bottom);
        using (var image = new MagickImage(path)) Assert.Equal(format, image.Format);
        // a lossless WebP stays lossless, so it can be turned again
        Assert.Null(_rotator.GetBlockReason(path, extension));
        Assert.Equal([path], Directory.GetFiles(_dir.Path));
    }

    [Theory]
    [InlineData(CompressionMethod.LZW)]
    [InlineData(CompressionMethod.Zip)]
    [InlineData(CompressionMethod.RLE)]
    public void Tiff_KeepsItsCompression(CompressionMethod compression)
    {
        string path = Write("photo.tif", MagickFormat.Tiff, image => image.Settings.Compression = compression);

        _rotator.Rotate(path, "tif", clockwise: true);

        using var image = new MagickImage(path);
        Assert.Equal(compression, image.Compression);
        Assert.Equal((20u, 40u), (image.Width, image.Height));
    }

    [Fact]
    public void Bmp3_KeepsItsAlphaChannel()
    {
        string path = _dir.Combine("photo.bmp");
        byte[] pixels = new byte[40 * 20 * 4];
        for (int i = 0; i < 40 * 20; i++) ((byte[])[255, 0, 0, (byte)(i % 40 * 6)]).CopyTo(pixels, i * 4);
        using (var source = new MagickImage(pixels, new PixelReadSettings(40, 20, StorageType.Char, PixelMapping.RGBA)))
        {
            source.Settings.SetDefine("bmp3:alpha", "true");
            source.Write(path, MagickFormat.Bmp3);
        }
        long before = new FileInfo(path).Length;

        _rotator.Rotate(path, "bmp", clockwise: true);

        using var image = new MagickImage(path);
        Assert.Equal(MagickFormat.Bmp3, image.Format);
        Assert.True(image.HasAlpha);
        Assert.Equal(before, new FileInfo(path).Length);
        using var rotated = image.GetPixels();
        // the left column, transparent before, is the top row now
        Assert.Equal(0, rotated.GetPixel(10, 0).ToColor()!.A);
        Assert.Equal(234, rotated.GetPixel(10, 39).ToColor()!.A);
    }

    [Theory]
    // 16-bit PNG written as such, the plain PNG writer would see that 8 bits are enough for these colors
    [InlineData("png", MagickFormat.Png48)]
    [InlineData("tif", MagickFormat.Tiff)]
    public void MoreThan8BitsPerColor_IsBlocked(string extension, MagickFormat format)
    {
        string path = Write("photo." + extension, format, image => image.Depth = 16);
        byte[] before = System.IO.File.ReadAllBytes(path);

        Assert.Contains("8 bits", _rotator.GetBlockReason(path, extension));
        Assert.Throws<InvalidOperationException>(() => _rotator.Rotate(path, extension, clockwise: true));
        Assert.Equal(before, System.IO.File.ReadAllBytes(path));
    }

    [Fact]
    public void JpegCompressedTiff_IsBlocked()
    {
        string path = Write("photo.tif", MagickFormat.Tiff, image => image.Settings.Compression = CompressionMethod.JPEG);

        Assert.Contains("lossy", _rotator.GetBlockReason(path, "tif"));
    }

    [Fact]
    public void Tiff_AppliesItsOrientationBeforeTurning()
    {
        string path = Write("photo.tif", MagickFormat.Tiff, image => image.Orientation = Orientation.RightTop);
        Assert.Equal((20u, 40u), (Shown(path).Width, Shown(path).Height));

        _rotator.Rotate(path, "tif", clockwise: true);

        using var image = new MagickImage(path);
        Assert.Equal((40u, 20u), (image.Width, image.Height));
        Assert.True(image.Orientation is Orientation.TopLeft or Orientation.Undefined);
        using var pixels = image.GetPixels();
        Assert.Equal(MagickColors.Blue, pixels.GetPixel(10, 10).ToColor());
    }

    [Fact]
    public void Rotate_KeepsTheModificationTime()
    {
        string jpeg = WriteJpeg(1);
        string png = Write("photo.png", MagickFormat.Png);
        var modified = new DateTime(2020, 5, 17, 10, 30, 0, DateTimeKind.Utc);
        System.IO.File.SetLastWriteTimeUtc(jpeg, modified);
        System.IO.File.SetLastWriteTimeUtc(png, modified);

        _rotator.Rotate(jpeg, "jpg", clockwise: true);
        _rotator.Rotate(png, "png", clockwise: true);

        Assert.Equal(modified, System.IO.File.GetLastWriteTimeUtc(jpeg));
        Assert.Equal(modified, System.IO.File.GetLastWriteTimeUtc(png));
    }

    [Theory]
    [InlineData("heic")]
    [InlineData("HEIF")]
    [InlineData("avif")]
    [InlineData("dng")]
    [InlineData("svg")]
    [InlineData("apng")]
    public void UnsupportedTypes_AreBlockedByExtension(string extension)
    {
        string path = _dir.CreateFile("photo." + extension);

        Assert.NotNull(_rotator.GetBlockReason(path, extension));
        Assert.Throws<InvalidOperationException>(() => _rotator.Rotate(path, extension, clockwise: true));
    }

    [Fact]
    public void LossyWebP_IsBlocked()
    {
        string path = Write("photo.webp", MagickFormat.WebP);
        byte[] before = System.IO.File.ReadAllBytes(path);

        Assert.Contains("lossy", _rotator.GetBlockReason(path, "webp"));
        Assert.Throws<InvalidOperationException>(() => _rotator.Rotate(path, "webp", clockwise: true));
        Assert.Equal(before, System.IO.File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData("gif", MagickFormat.Gif)]
    [InlineData("webp", MagickFormat.WebP)]
    public void Animations_AreBlocked(string extension, MagickFormat format)
    {
        string path = _dir.Combine("anim." + extension);
        using (var images = new MagickImageCollection())
        {
            images.Add(CreateImage());
            images.Add(CreateImage(green: true));
            foreach (var image in images) image.Settings.SetDefine(MagickFormat.WebP, "lossless", true);
            images.Write(path, format);
        }

        Assert.Contains("animated", _rotator.GetBlockReason(path, extension));
    }

    [Fact]
    public void DamagedJpeg_IsLeftAsItWas()
    {
        string path = _dir.Combine("broken.jpg");
        System.IO.File.WriteAllBytes(path, [0xFF, 0xD8, 0xFF, 0xE1, 0x00]);

        Assert.ThrowsAny<Exception>(() => _rotator.Rotate(path, "jpg", clockwise: true));
        Assert.Equal([0xFF, 0xD8, 0xFF, 0xE1, 0x00], System.IO.File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(_dir.Path));
    }
}
