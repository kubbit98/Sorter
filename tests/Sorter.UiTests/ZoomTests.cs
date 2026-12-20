namespace Sorter.UiTests;

public class ZoomTests(BrowserFixture browser) : UiTest(browser)
{
    private ILocator Zoom => Page.Locator("#photoModal");
    private ILocator ZoomedPhoto => Zoom.Locator("#zoom img");

    private async Task<LocatorBoundingBoxResult> OpenZoomAsync()
    {
        await ClickAsync(MainPhoto);
        await Expect(Zoom).ToHaveClassAsync(new System.Text.RegularExpressions.Regex(@"\bshow\b"));
        await Expect(ZoomedPhoto).ToBeVisibleAsync();
        // the dialog fades in
        await Page.WaitForTimeoutAsync(500);
        return (await ZoomedPhoto.BoundingBoxAsync())!;
    }

    [Theory]
    [InlineData(SampleFiles.Photo)]
    [InlineData(SampleFiles.SmallPhoto)]
    public async Task Zoom_IsAtLeastAsLargeAsTheMainView(string file)
    {
        await GoToFileAsync(file);
        await Expect(MainPhoto).ToBeVisibleAsync();
        var main = (await MainPhoto.BoundingBoxAsync())!;

        var zoomed = await OpenZoomAsync();

        Assert.True(zoomed.Width >= main.Width - 1 && zoomed.Height >= main.Height - 1,
            $"zoom {zoomed.Width}x{zoomed.Height}, main view {main.Width}x{main.Height}");
    }

    [Fact]
    public async Task Zoom_ZoomsInWithTheWheelAndClosesWithEscape()
    {
        var zoomed = await OpenZoomAsync();

        await Page.Mouse.MoveAsync(zoomed.X + zoomed.Width / 2, zoomed.Y + zoomed.Height / 2);
        await Page.Mouse.WheelAsync(0, -100);
        await Expect(Zoom.Locator("#zoom")).ToHaveAttributeAsync("style", new System.Text.RegularExpressions.Regex(@"scale\(1\.4\)"));

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Zoom).ToBeHiddenAsync();
    }
}
