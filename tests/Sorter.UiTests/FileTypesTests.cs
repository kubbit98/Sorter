namespace Sorter.UiTests;

public class FileTypesTests(BrowserFixture browser) : UiTest(browser)
{
    [Fact]
    public async Task Heic_IsShownButCantBeRotated()
    {
        await GoToFileAsync(SampleFiles.Heic);

        Assert.False((await WaitForShownPhotoAsync(portrait: false)).IsPortrait);
        await Expect(RotateClockwise).ToBeDisabledAsync();
        await Expect(RotateCounterclockwise).ToBeDisabledAsync();
        // the reason is the tooltip of the row with both buttons
        await Expect(RotateClockwise.Locator("xpath=../..")).ToHaveAttributeAsync("title", "Rotating HEIF and AVIF photos would lose quality");
    }

    [Fact]
    public async Task Text_ShowsItsContent()
    {
        await GoToFileAsync(SampleFiles.Text);

        await Expect(Page.Locator("#txtcontent")).ToHaveTextAsync(SampleFiles.TextContent);
        await Expect(RotateClockwise).ToBeHiddenAsync();
    }

    [Fact]
    public async Task Audio_ShowsAPlayer()
    {
        await GoToFileAsync(SampleFiles.Audio);

        await Expect(Page.Locator("#audioTagId")).ToBeVisibleAsync();
        await Expect(RotateClockwise).ToBeHiddenAsync();
    }

    [Fact]
    public async Task PhotoInASubfolder_ShowsItsFolderAndLoads()
    {
        await GoToFileAsync(SampleFiles.SubfolderPhoto);

        await Expect(CurrentFolder).ToHaveTextAsync(Path.Combine(App.Source, SampleFiles.Subfolder) + Path.DirectorySeparatorChar);
        // spaces and Polish letters in the address of the photo
        Assert.Equal("red", (await WaitForShownPhotoAsync(portrait: false)).Left);
    }
}
