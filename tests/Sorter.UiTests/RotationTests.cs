using System.Text.RegularExpressions;
using ImageMagick;

namespace Sorter.UiTests;

public class RotationTests(BrowserFixture browser) : UiTest(browser)
{
    private static ushort? ReadOrientation(string path)
    {
        using var image = new MagickImage(path);
        return image.GetExifProfile()?.GetValue(ExifTag.Orientation)?.Value;
    }

    // the compressed image after the start of scan marker, it changes only when the photo is encoded again
    private static byte[] JpegImageData(string path)
    {
        byte[] jpeg = File.ReadAllBytes(path);
        for (int i = 2; i < jpeg.Length - 1; i++)
            if (jpeg[i] == 0xFF && jpeg[i + 1] == 0xDA) return jpeg[i..];
        throw new InvalidDataException("No image data");
    }

    [Fact]
    public async Task RotatingAPhoto_TurnsItOnScreenAndInTheFileWithoutEncodingItAgain()
    {
        string path = Path.Combine(App.Source, SampleFiles.Photo);
        byte[] imageData = JpegImageData(path);
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Photo);
        Assert.Equal("red", (await WaitForShownPhotoAsync(portrait: false)).Left);

        await StepAsync("Rotate clockwise", async () =>
        {
            await ClickAsync(RotateClockwise);
            // the left half is on top now
            Assert.Equal("red", (await WaitForShownPhotoAsync(portrait: true)).Top);
            await Expect(DetailsSummary).ToHaveTextAsync(new Regex("^800×1200 · "));
        });
        Assert.Equal((ushort)6, ReadOrientation(path));

        await StepAsync("Rotate counterclockwise twice", async () =>
        {
            await ClickAsync(RotateCounterclockwise);
            Assert.Equal("red", (await WaitForShownPhotoAsync(portrait: false)).Left);
            await ClickAsync(RotateCounterclockwise);
            Assert.Equal("blue", (await WaitForShownPhotoAsync(portrait: true)).Top);
        });
        Assert.Equal((ushort)8, ReadOrientation(path));
        Assert.Equal(imageData, JpegImageData(path));
        await Expect(Toasts).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Video_HidesTheRotateButtonsWithoutMovingTheFolders()
    {
        await Expect(RotateClockwise).ToBeEnabledAsync();
        float folderTop = (await Button("A").BoundingBoxAsync())!.Y;

        await GoToFileAsync(SampleFiles.Video);

        await Expect(RotateClockwise).ToBeHiddenAsync();
        await Expect(RotateCounterclockwise).ToBeHiddenAsync();
        Assert.Equal(folderTop, (await Button("A").BoundingBoxAsync())!.Y);
    }
}
