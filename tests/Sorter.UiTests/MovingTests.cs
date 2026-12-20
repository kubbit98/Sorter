namespace Sorter.UiTests;

public class MovingTests(BrowserFixture browser) : UiTest(browser)
{
    private string InFolder(string folder, string name) => Path.Combine(App.Destination, folder, name);

    [Fact]
    public async Task MovingAFile_PutsItInTheFolderAndShowsTheNextOne()
    {
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Photo);

        await ClickAsync(Button("A"));

        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.SmallPhoto);
        await WaitForFileAsync(InFolder("A", SampleFiles.Photo));
        Assert.False(File.Exists(Path.Combine(App.Source, SampleFiles.Photo)));
        await Expect(Toasts).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task GoingBackToAMovedFile_LetsItBeMovedSomewhereElse()
    {
        await ClickAsync(Button("A"));
        await WaitForFileAsync(InFolder("A", SampleFiles.Photo));

        await StepAsync("Go back to the moved file", async () =>
        {
            await ClickAsync(Button("Back"));
            await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Photo);
            await Expect(CurrentFolder).ToHaveTextAsync(Path.Combine(App.Destination, "A") + Path.DirectorySeparatorChar);
        });
        await StepAsync("Move it to B", async () =>
        {
            await ClickAsync(Button("B"));
            await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.SmallPhoto);
            await WaitForFileAsync(InFolder("B", SampleFiles.Photo));
        });

        Assert.False(File.Exists(InFolder("A", SampleFiles.Photo)));
        await Expect(Toasts).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task MovingAFileToTheFolderItIsIn_OnlyGoesToTheNextFile()
    {
        await ClickAsync(Button("A"));
        await WaitForFileAsync(InFolder("A", SampleFiles.Photo));
        await ClickAsync(Button("Back"));
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Photo);

        await ClickAsync(Button("A"));

        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.SmallPhoto);
        await Expect(Toasts).ToHaveCountAsync(0);
        Assert.True(File.Exists(InFolder("A", SampleFiles.Photo)));
    }

    [Fact]
    public async Task NameTakenInTheFolder_KeepsTheFileWhereItIs()
    {
        File.WriteAllText(InFolder("A", SampleFiles.Photo), "another file with the same name");

        await ClickAsync(Button("A"));

        await Expect(Toasts).ToContainTextAsync("a file with that name already exists in destination");
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Photo);
        Assert.True(File.Exists(Path.Combine(App.Source, SampleFiles.Photo)));
        Assert.Equal("another file with the same name", File.ReadAllText(InFolder("A", SampleFiles.Photo)));
    }

    [Fact]
    public async Task SortingAllFiles_PutsEachInItsFolder()
    {
        string[] folders = SampleFiles.DestinationFolders;
        for (int i = 0; i < SampleFiles.All.Length; i++)
        {
            string name = SampleFiles.All[i], folder = folders[i % folders.Length];
            await StepAsync($"Move {name} to {folder}", async () =>
            {
                await Expect(CurrentFileName).ToHaveTextAsync(name);
                await ClickAsync(Button(folder));
            });
        }

        await Expect(FinalScreen).ToBeVisibleAsync();
        for (int i = 0; i < SampleFiles.All.Length; i++)
            await WaitForFileAsync(InFolder(folders[i % folders.Length], SampleFiles.All[i]));
        // only the emptied subfolder is left
        Assert.Empty(Directory.GetFiles(App.Source, "*", SearchOption.AllDirectories));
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
