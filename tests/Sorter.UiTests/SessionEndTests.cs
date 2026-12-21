namespace Sorter.UiTests;

public class SessionEndTests(BrowserFixture browser) : UiTest(browser)
{
    private ILocator ShutDownMessage => Page.GetByText("The app has been shut down, you can close this tab.");

    private string LogAfterShutdownStarted()
    {
        string log = App.ReadLog();
        int start = log.IndexOf("Application is shutting down...");
        Assert.True(start >= 0, "The app didn't start shutting down");
        return log[start..];
    }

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
            // the test's tab wasn't opened by the app, so the browser doesn't let the page close it
            await Expect(ShutDownMessage).ToBeVisibleAsync();
            Assert.True(await App.WaitForExitAsync(TimeSpan.FromSeconds(5)), "The app still runs");
        });
        Assert.Equal(0, App.ExitCode);
        string log = LogAfterShutdownStarted();
        // a reconnecting page negotiates a new connection first
        Assert.DoesNotContain("/_blazor/negotiate", log);
        Assert.Contains("You can close browser and console window now", log);
    }

    [Fact]
    public async Task TabOpenedByAScript_ClosesItselfAndTheAppStops()
    {
        // like the tab the app opens on start, the browser lets the page close a tab opened by a script;
        // noopener, so it doesn't get a copy of this tab's session storage and starts on the first screen
        var tab = await Page.RunAndWaitForPopupAsync(() => Page.EvaluateAsync("url => { window.open(url, '_blank', 'noopener'); }", App.Url));
        await tab.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var closed = new TaskCompletionSource();
        tab.Close += (_, _) => closed.TrySetResult();

        await StepAsync("Shut down in that tab", async () =>
        {
            ExpectAppToStop();
            var shutDown = tab.GetByRole(AriaRole.Button, new() { Name = "Shut down" });
            // the page is prerendered, a click does nothing until Blazor connects to the server
            for (int attempt = 0; attempt < 10 && !closed.Task.IsCompleted; attempt++)
            {
                try
                {
                    await shutDown.ClickAsync(new() { Timeout = 2000 });
                }
                catch (TimeoutException) { }
                catch (PlaywrightException) when (closed.Task.IsCompleted) { }
                await Task.WhenAny(closed.Task, Task.Delay(1000));
            }
            Assert.True(closed.Task.IsCompleted, "The tab is still open");
            Assert.True(await App.WaitForExitAsync(TimeSpan.FromSeconds(5)), "The app still runs");
        });
        Assert.Equal(0, App.ExitCode);
    }

    [Fact]
    public async Task AnotherOpenTab_DoesntKeepTheAppRunning()
    {
        var otherTab = await Page.Context.NewPageAsync();
        await otherTab.GotoAsync(App.Url, new() { WaitUntil = WaitUntilState.NetworkIdle });
        await Expect(otherTab.GetByRole(AriaRole.Button, new() { Name = "Init session" })).ToBeVisibleAsync();
        await Page.BringToFrontAsync();

        await StepAsync("Shut down from the menu", async () =>
        {
            ExpectAppToStop();
            await ClickAsync(Button("More"));
            await ClickAsync(Button("Shut down"));
            await Expect(ShutDownMessage).ToBeVisibleAsync();
            // the other tab reconnects, the app waits for it up to its shutdown timeout of 3 s
            Assert.True(await App.WaitForExitAsync(TimeSpan.FromSeconds(10)), "The app still runs");
        });
        Assert.Equal(0, App.ExitCode);
    }
}
