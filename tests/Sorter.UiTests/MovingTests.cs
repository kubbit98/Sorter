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

    // a player removed from the page kept downloading its file, and on Windows a file being sent can't be moved
    [Fact]
    public async Task MovingAVideo_StopsItsDownload()
    {
        await GoToFileAsync(SampleFiles.SmallPhoto);
        string url = App.Url + "/src/" + SampleFiles.Video;
        bool moving = false;
        var aborted = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        // the player is loaded once more after it's shown, which aborts its first request
        Page.RequestFailed += (_, request) => { if (moving && request.Url == url) aborted.TrySetResult(request.Failure); };
        // as slow as a large video is on a fast connection, so the download is still going when the file is moved;
        // only the video, a slow connection to Blazor would slow the clicks down
        var cdp = await Page.Context.NewCDPSessionAsync(Page);
        await cdp.SendAsync("Network.enable");
        await cdp.SendAsync("Network.emulateNetworkConditionsByRule", new Dictionary<string, object>
        {
            ["offline"] = false,
            ["matchedNetworkConditions"] = new[]
            {
                new Dictionary<string, object> { ["urlPattern"] = url, ["latency"] = 0, ["downloadThroughput"] = 1000, ["uploadThroughput"] = -1 },
            },
        });

        await StepAsync("Show the video", async () =>
        {
            var response = Page.WaitForResponseAsync(url, new() { Timeout = 10000 });
            await ClickAsync(Button("Next"));
            await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Video);
            await response;
            // NETWORK_LOADING
            Assert.Equal(2, await Page.EvaluateAsync<int>("() => document.getElementById('videoTagId').networkState"));
        });
        await StepAsync("Move it", async () =>
        {
            moving = true;
            await ClickAsync(Button("A"));
            await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Heic);
            Assert.Equal("net::ERR_ABORTED", await aborted.Task.WaitAsync(TimeSpan.FromSeconds(3)));
        });

        await WaitForFileAsync(InFolder("A", SampleFiles.Video));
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
