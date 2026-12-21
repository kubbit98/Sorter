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
    public async Task Volume_IsKeptAfterAPhotoAndAReload()
    {
        await GoToFileAsync(SampleFiles.Video);
        await Page.EvaluateAsync("() => { const video = document.getElementById('videoTagId'); video.volume = 0.3; video.muted = true; }");

        await StepAsync("Go to a photo and back", async () =>
        {
            await ClickAsync(Button("Next"));
            await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Heic);
            await ClickAsync(Button("Back"));
            await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Video);
        });
        await ExpectVolumeAsync("videoTagId");

        await StepAsync("Reload the page and go to the audio", async () =>
        {
            await Page.ReloadAsync(new() { WaitUntil = WaitUntilState.NetworkIdle });
            await Page.Locator("#controlColumn").WaitForAsync();
            await GoToFileAsync(SampleFiles.Audio);
        });
        await ExpectVolumeAsync("audioTagId");
    }

    private Task ExpectVolumeAsync(string playerId) =>
        Page.WaitForFunctionAsync(
            "id => { const player = document.getElementById(id); return player && player.volume === 0.3 && player.muted; }",
            playerId, new() { Timeout = 5000 });

    [Fact]
    public async Task PhotoInASubfolder_ShowsItsFolderAndLoads()
    {
        await GoToFileAsync(SampleFiles.SubfolderPhoto);

        await Expect(CurrentFolder).ToHaveTextAsync(Path.Combine(App.Source, SampleFiles.Subfolder) + Path.DirectorySeparatorChar);
        // spaces and Polish letters in the address of the photo
        Assert.Equal("red", (await WaitForShownPhotoAsync(portrait: false)).Left);
    }
}
