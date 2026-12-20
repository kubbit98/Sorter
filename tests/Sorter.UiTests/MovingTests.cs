namespace Sorter.UiTests;

public class MovingTests(BrowserFixture browser) : UiTest(browser)
{
    [Fact]
    public async Task MovingAFile_PutsItInTheFolderAndShowsTheNextOne()
    {
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Photo);

        await ClickAsync(Button("A"));

        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.SmallPhoto);
        await WaitForFileAsync(Path.Combine(App.Destination, "A", SampleFiles.Photo));
        Assert.False(File.Exists(Path.Combine(App.Source, SampleFiles.Photo)));
        await Expect(Toasts).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task PreviousFileCaption_NamesTheFileOnce()
    {
        await ClickAsync(Button("Next"));
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.SmallPhoto);

        var caption = Page.Locator("#previewColumn p", new() { HasTextString = "Previous file:" });
        await Expect(caption).ToContainTextAsync($"Previous file: {SampleFiles.Photo}");
        // the second line only tells the folder
        string text = (await caption.TextContentAsync())!;
        Assert.Single(text.Split(SampleFiles.Photo)[1..]);
        Assert.Contains("(in ", text);
    }
}
