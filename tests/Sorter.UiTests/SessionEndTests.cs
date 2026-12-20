namespace Sorter.UiTests;

public class SessionEndTests(BrowserFixture browser) : UiTest(browser)
{
    [Fact]
    public async Task GoingThroughAllFiles_EndsWithTheFinalScreenFromWhichTheAppShutsDown()
    {
        await StepAsync("Go through all files", async () =>
        {
            foreach (string name in SampleFiles.All)
            {
                await Expect(CurrentFileName).ToHaveTextAsync(name);
                await ClickAsync(Button("Next"));
            }
            await Expect(FinalScreen).ToBeVisibleAsync();
        });
        await StepAsync("Go back to the last file and to the end again", async () =>
        {
            await ClickAsync(Button("Back"));
            await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.All[^1]);
            await ClickAsync(Button("Next"));
            await Expect(FinalScreen).ToBeVisibleAsync();
        });

        await StepAsync("Shut down", async () =>
        {
            ExpectAppToStop();
            await ClickAsync(Button("Shut down"));
            // the page reconnects while the app stops, which then waits for the host's shutdown timeout of 30 s
            Assert.True(await App.WaitForExitAsync(TimeSpan.FromSeconds(45)), "The app still runs");
        });
        Assert.Equal(0, App.ExitCode);
        Assert.Contains("You can close browser and console window now", App.ReadLog());
    }
}
