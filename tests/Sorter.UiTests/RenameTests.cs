namespace Sorter.UiTests;

public class RenameTests(BrowserFixture browser) : UiTest(browser)
{
    private ILocator NameInput => Page.GetByRole(AriaRole.Textbox, new() { Name = "New file name" });
    private ILocator SaveName => Button("Save new name");
    private string InSource(string name) => Path.Combine(App.Source, name);

    // put in at once without any key, like a paste with the mouse
    private Task PasteNameAsync(string name) => NameInput.FillAsync(name);

    [Fact]
    public async Task RenamingWithTheButtons_RenamesTheFileOnDisk()
    {
        await ClickAsync(Button("Rename file"));
        await Expect(NameInput).ToHaveValueAsync("01_beach");

        await PasteNameAsync("beach at noon");
        await ClickAsync(SaveName);

        await Expect(CurrentFileName).ToHaveTextAsync("beach at noon.jpg");
        await Expect(NameInput).ToBeHiddenAsync();
        Assert.True(File.Exists(InSource("beach at noon.jpg")));
        Assert.False(File.Exists(InSource(SampleFiles.Photo)));
        await StepAsync("Move the renamed file", async () =>
        {
            await ClickAsync(Button("A"));
            await WaitForFileAsync(Path.Combine(App.Destination, "A", "beach at noon.jpg"));
        });
    }

    [Fact]
    public async Task RenamingWithF2AndEnter_RenamesTheFile()
    {
        await Page.Keyboard.PressAsync("F2");
        await Expect(NameInput).ToBeFocusedAsync();

        await NameInput.SelectTextAsync();
        await NameInput.PressSequentiallyAsync("beach");
        await NameInput.PressAsync("Enter");

        await Expect(CurrentFileName).ToHaveTextAsync("beach.jpg");
        Assert.True(File.Exists(InSource("beach.jpg")));
    }

    [Fact]
    public async Task Escape_CancelsRenaming()
    {
        await Page.Keyboard.PressAsync("F2");
        await PasteNameAsync("something else");

        await NameInput.PressAsync("Escape");

        await Expect(NameInput).ToBeHiddenAsync();
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Photo);
        Assert.True(File.Exists(InSource(SampleFiles.Photo)));
    }

    [Fact]
    public async Task NameOfAnotherFile_IsRefused()
    {
        await ClickAsync(Button("Rename file"));
        await PasteNameAsync(Path.GetFileNameWithoutExtension(SampleFiles.SecondPhoto));

        await ClickAsync(SaveName);

        await Expect(Toasts).ToContainTextAsync("a file with that name already exists");
        // the field stays open, so the name can be corrected
        await Expect(NameInput).ToBeVisibleAsync();
        await NameInput.PressAsync("Escape");
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Photo);
        Assert.True(File.Exists(InSource(SampleFiles.Photo)));
        Assert.True(File.Exists(InSource(SampleFiles.SecondPhoto)));
    }

    [Fact]
    public async Task InvalidName_CantBeSaved()
    {
        await ClickAsync(Button("Rename file"));

        await PasteNameAsync("beach/noon");

        await Expect(NameInput).ToHaveClassAsync(new System.Text.RegularExpressions.Regex(@"\bis-invalid\b"));
        await Expect(SaveName).ToBeDisabledAsync();
        await NameInput.PressAsync("Enter");
        await Expect(NameInput).ToBeVisibleAsync();
        await NameInput.PressAsync("Escape");
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Photo);
        Assert.True(File.Exists(InSource(SampleFiles.Photo)));
    }

    [Fact]
    public async Task PastedName_IsCheckedRightAway()
    {
        await ClickAsync(Button("Rename file"));
        await Expect(SaveName).ToBeDisabledAsync();

        await PasteNameAsync("beach/noon");
        await Expect(NameInput).ToHaveClassAsync(new System.Text.RegularExpressions.Regex(@"\bis-invalid\b"));
        await Expect(SaveName).ToBeDisabledAsync();

        await PasteNameAsync("beach at noon");
        await Expect(NameInput).Not.ToHaveClassAsync(new System.Text.RegularExpressions.Regex(@"\bis-invalid\b"));
        await Expect(SaveName).ToBeEnabledAsync();

        // the current name again, there is nothing to save
        await PasteNameAsync("01_beach");
        await Expect(SaveName).ToBeDisabledAsync();
    }
}
