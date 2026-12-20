using System.Text.RegularExpressions;
using ImageMagick;

namespace Sorter.UiTests;

public class RotationTests(BrowserFixture browser) : UiTest(browser)
{
    private ILocator RotateWarning => Page.Locator("#rotateWarningModal");

    private async Task ConfirmRotationAsync(bool dontAskAgain)
    {
        await Expect(RotateWarning).ToBeVisibleAsync();
        if (dontAskAgain) await RotateWarning.GetByLabel("I understand the risk, don't ask again in this session").CheckAsync();
        await ClickAsync(RotateWarning.GetByRole(AriaRole.Button, new() { Name = "Rotate", Exact = true }));
        await Expect(RotateWarning).ToBeHiddenAsync();
    }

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
            await ConfirmRotationAsync(dontAskAgain: true);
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
        await Expect(RotateWarning).ToBeHiddenAsync();
        await Expect(Toasts).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task RotateWarning_Cancelled_LeavesTheFileAsItWas()
    {
        string path = Path.Combine(App.Source, SampleFiles.Photo);
        byte[] original = File.ReadAllBytes(path);

        await StepAsync("Cancel", async () =>
        {
            await ClickAsync(RotateClockwise);
            await Expect(RotateWarning).ToBeVisibleAsync();
            await Expect(RotateWarning).ToContainTextAsync("Try rotating copies of a few of your photos first");
            await ClickAsync(RotateWarning.GetByRole(AriaRole.Button, new() { Name = "Cancel" }));
            await Expect(RotateWarning).ToBeHiddenAsync();
        });
        await StepAsync("Close with Escape", async () =>
        {
            await ClickAsync(RotateCounterclockwise);
            // Bootstrap takes the Escape key once the dialog has faded in and got the focus
            await Expect(RotateWarning).ToBeFocusedAsync();
            // the keys of the main view don't reach it while the dialog is open
            await Page.Keyboard.PressAsync("ArrowRight");
            await Page.Keyboard.PressAsync("Escape");
            await Expect(RotateWarning).ToBeHiddenAsync();
        });

        Assert.Equal("red", (await WaitForShownPhotoAsync(portrait: false)).Left);
        Assert.Equal(original, File.ReadAllBytes(path));
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Photo);
    }

    [Fact]
    public async Task RotateWarning_ConfirmedOnlyOnce_IsShownAgain()
    {
        string path = Path.Combine(App.Source, SampleFiles.Photo);

        await ClickAsync(RotateClockwise);
        await ConfirmRotationAsync(dontAskAgain: false);
        Assert.Equal("red", (await WaitForShownPhotoAsync(portrait: true)).Top);
        Assert.Equal((ushort)6, ReadOrientation(path));

        await ClickAsync(RotateClockwise);
        await Expect(RotateWarning).ToBeVisibleAsync();
    }

    [Fact]
    public async Task RotateWarning_Accepted_IsNotShownAgainAfterAReload()
    {
        string path = Path.Combine(App.Source, SampleFiles.Photo);
        await ClickAsync(RotateClockwise);
        await ConfirmRotationAsync(dontAskAgain: true);
        Assert.Equal("red", (await WaitForShownPhotoAsync(portrait: true)).Top);

        await StepAsync("Reload and rotate again", async () =>
        {
            await Page.ReloadAsync();
            // set once the page is connected, a click before that does nothing
            await Page.WaitForFunctionAsync("() => !!dotNetObjRef");
            await ClickAsync(RotateClockwise);
            Assert.Equal("blue", (await WaitForShownPhotoAsync(portrait: false)).Left);
        });

        Assert.Equal((ushort)3, ReadOrientation(path));
        await Expect(RotateWarning).ToBeHiddenAsync();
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
