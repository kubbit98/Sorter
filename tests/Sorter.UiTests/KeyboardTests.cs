namespace Sorter.UiTests;

public class KeyboardTests(BrowserFixture browser) : UiTest(browser)
{
    private ILocator KeyBindsDialog => Page.Locator("#keyBindsModal");

    private async Task OpenKeyBindsDialogAsync()
    {
        await ClickAsync(Button("More"));
        await ClickAsync(Button("Keybinding configuration"));
        await Expect(KeyBindsDialog).ToBeVisibleAsync();
    }

    private async Task BindKeyAsync(string folder, string key)
    {
        var button = KeyBindsDialog.GetByRole(AriaRole.Button, new() { Name = folder, Exact = true });
        await ClickAsync(button);
        // the app starts listening for the key after a round trip to the server
        await Expect(button).ToHaveClassAsync("btn btn-info");
        await Page.Keyboard.PressAsync(key);
    }

    private async Task SaveKeyBindsAsync()
    {
        // a toast of an earlier save can still be shown, slowed down tests see both
        await MarkToastsAsSeenAsync();
        await ClickAsync(Button("Save new keybindings"));
        await Expect(NewToasts).ToContainTextAsync("Settings are saved");
        await Expect(KeyBindsDialog).ToBeHiddenAsync();
    }

    [Fact]
    public async Task Arrows_GoToTheNextAndThePreviousFile()
    {
        await Page.Keyboard.PressAsync("ArrowRight");
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.SmallPhoto);
        await Page.Keyboard.PressAsync("ArrowRight");
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Video);

        await Page.Keyboard.PressAsync("ArrowLeft");
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.SmallPhoto);
    }

    [Fact]
    public async Task ConfiguredKeys_MoveFilesToTheirFolders()
    {
        await StepAsync("Bind 1 to A and 2 to B", async () =>
        {
            await OpenKeyBindsDialogAsync();
            await BindKeyAsync("A", "1");
            await Expect(KeyBindsDialog.GetByRole(AriaRole.Button, new() { Name = "A (1)", Exact = true })).ToBeVisibleAsync();
            await BindKeyAsync("B", "2");
            await SaveKeyBindsAsync();
        });
        await Expect(Button("A (1)")).ToBeVisibleAsync();
        await Expect(Button("B (2)")).ToBeVisibleAsync();
        await Expect(Button("C")).ToBeVisibleAsync();
        Assert.Contains("\"1\"", File.ReadAllText(Path.Combine(App.Root, "keybinds.json")));

        await StepAsync("Move files with the keys", async () =>
        {
            await Page.Keyboard.PressAsync("1");
            await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.SmallPhoto);
            await Page.Keyboard.PressAsync("2");
            await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Video);
            // not bound
            await Page.Keyboard.PressAsync("3");
        });

        await WaitForFileAsync(Path.Combine(App.Destination, "A", SampleFiles.Photo));
        await WaitForFileAsync(Path.Combine(App.Destination, "B", SampleFiles.SmallPhoto));
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Video);
        Assert.True(File.Exists(Path.Combine(App.Source, SampleFiles.Video)));
    }

    [Fact]
    public async Task Space_ClearsAKey()
    {
        await OpenKeyBindsDialogAsync();
        await BindKeyAsync("A", "1");
        await SaveKeyBindsAsync();
        await Expect(Button("A (1)")).ToBeVisibleAsync();

        await StepAsync("Clear the key of A", async () =>
        {
            await OpenKeyBindsDialogAsync();
            await BindKeyAsync("A (1)", " ");
            await SaveKeyBindsAsync();
        });

        await Expect(Button("A")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("1");
        await Page.WaitForTimeoutAsync(1000);
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Photo);
        Assert.True(File.Exists(Path.Combine(App.Source, SampleFiles.Photo)));
    }
}
