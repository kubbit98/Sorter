using System.Text.Json;
using Xunit.Sdk;

namespace Sorter.UiTests;

/// <summary>
/// Starts the app with the sample files, opens it in a new browser tab and initiates a session. Every test is traced;
/// the trace is kept in TestResults/traces when the test fails, or always with TRACE=1.
/// </summary>
public abstract class UiTest(BrowserFixture browser) : IAsyncLifetime
{
    private IBrowserContext? _context;
    private readonly List<string> _browserErrors = [];
    private bool _cleanedUp;
    private bool _appStopped;

    protected SorterApp App { get; private set; } = null!;
    protected IPage Page { get; private set; } = null!;

    protected ILocator CurrentFileName => Page.Locator("#controlColumn strong").First;
    /// <summary>Folder of the current file, with a separator at the end.</summary>
    protected ILocator CurrentFolder => Page.Locator("#controlColumn span.d-inline-block").First;
    protected ILocator FinalScreen => Page.GetByText("No more files to sort!");
    protected ILocator MainPhoto => Page.Locator("#mediaDiv > img");
    protected ILocator Details => Page.Locator("#mediaInfo");
    protected ILocator DetailsSummary => Details.Locator(":scope > div").First;
    protected ILocator RotateClockwise => Button("Rotate 90° clockwise");
    protected ILocator RotateCounterclockwise => Button("Rotate 90° counterclockwise");
    protected ILocator Toasts => Page.Locator(".blazored-toast");
    /// <summary>Toasts shown after the last <see cref="MarkToastsAsSeenAsync"/>.</summary>
    protected ILocator NewToasts => Page.Locator(".blazored-toast:not([data-seen])");

    // the toasts are keyed, so a mark stays with its toast until it disappears
    protected Task MarkToastsAsSeenAsync() =>
        Page.EvaluateAsync("() => document.querySelectorAll('.blazored-toast').forEach(toast => toast.dataset.seen = '')");

    protected ILocator Button(string name) => Page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    public async ValueTask InitializeAsync()
    {
        try
        {
            App = await SorterApp.StartAsync();
            _context = await browser.Browser.NewContextAsync(new() { ViewportSize = new() { Width = 1600, Height = 1000 } });
            await _context.Tracing.StartAsync(new() { Title = TestName, Screenshots = true, Snapshots = true, Sources = true });
            Page = await _context.NewPageAsync();
            Page.PageError += (_, error) => { if (!_appStopped) _browserErrors.Add(error); };
            Page.Console += (_, message) => { if (message.Type == "error" && !_appStopped) _browserErrors.Add(message.Text); };
            await StepAsync("Open the app and initiate a session", InitSessionAsync);
        }
        catch
        {
            await CleanUpAsync(failed: true);
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        bool failed = TestContext.Current.TestState?.Result == TestResult.Failed;
        string[] errors = await CleanUpAsync(failed);
        if (errors.Length > 0) throw new XunitException("The browser reported errors:\n" + string.Join("\n", errors));
    }

    private async Task InitSessionAsync()
    {
        await Page.GotoAsync(App.Url, new() { WaitUntil = WaitUntilState.NetworkIdle });
        // the page is prerendered, a click does nothing until Blazor connects to the server
        for (int attempt = 0; attempt < 10; attempt++)
        {
            await ClickAsync(Button("Init session"));
            try
            {
                await Page.Locator("#controlColumn").WaitForAsync(new() { Timeout = 3000 });
                return;
            }
            catch (TimeoutException) { }
        }
        throw new TimeoutException("The session didn't start");
    }

    /// <summary>Saves the trace and the app's log of a failed test, then stops the app. Returns the browser's errors.</summary>
    private async Task<string[]> CleanUpAsync(bool failed)
    {
        if (_cleanedUp) return [];
        _cleanedUp = true;
        string[] errors = [.. _browserErrors];
        failed |= errors.Length > 0;
        if (_context != null)
        {
            string? trace = null;
            if (failed || RunOptions.KeepAllTraces)
            {
                Directory.CreateDirectory(RunOptions.TraceDirectory);
                trace = Path.Combine(RunOptions.TraceDirectory, FileName + ".zip");
            }
            await _context.Tracing.StopAsync(new() { Path = trace });
            await _context.DisposeAsync();
            if (trace != null) TestContext.Current.TestOutputHelper?.WriteLine($"Trace: {trace}");
        }
        if (App != null)
        {
            if (failed)
            {
                Directory.CreateDirectory(RunOptions.TraceDirectory);
                File.WriteAllText(Path.Combine(RunOptions.TraceDirectory, FileName + ".log"), App.ReadLog());
            }
            await App.DisposeAsync();
        }
        return errors;
    }

    private static string TestName => TestContext.Current.Test?.TestDisplayName ?? "test";

    private static string FileName
    {
        get
        {
            // the display name has the arguments of a theory too, so each case gets its own trace
            string name = TestName.StartsWith(typeof(UiTest).Namespace + ".") ? TestName[(typeof(UiTest).Namespace!.Length + 1)..] : TestName;
            return string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is ' ' or '"' or ':' ? '_' : c));
        }
    }

    /// <summary>Groups the actions in the trace under a title.</summary>
    protected async Task StepAsync(string title, Func<Task> step)
    {
        await _context!.Tracing.GroupAsync(title);
        try
        {
            await step();
        }
        finally
        {
            await _context.Tracing.GroupEndAsync();
        }
    }

    /// <summary>From now on the page loses its connection to the app, the errors it reports about it are expected.</summary>
    protected void ExpectAppToStop() => _appStopped = true;

    /// <summary>Clicks the element, outlining it first when the browser window is shown.</summary>
    protected async Task ClickAsync(ILocator locator)
    {
        if (RunOptions.Headed) await locator.HighlightAsync();
        await locator.ClickAsync();
    }

    protected async Task GoToFileAsync(string name)
    {
        for (int i = 0; i < 10; i++)
        {
            string? current = await CurrentFileName.TextContentAsync();
            if (current == name) return;
            await ClickAsync(Button("Next"));
            await Expect(CurrentFileName).Not.ToHaveTextAsync(current ?? "");
        }
        throw new InvalidOperationException($"{name} isn't among the files");
    }

    protected record ShownPhoto(int Width, int Height, string Top, string Left)
    {
        public bool IsPortrait => Height > Width;
    }

    /// <summary>
    /// Waits until the main photo is loaded in the given orientation and tells the color at the top middle
    /// and the left middle of the photo as shown.
    /// </summary>
    protected async Task<ShownPhoto> WaitForShownPhotoAsync(bool portrait)
    {
        await Page.WaitForFunctionAsync(
            "portrait => { const img = document.querySelector('#mediaDiv > img'); return !!img && img.complete && img.naturalWidth > 0 && (img.naturalHeight > img.naturalWidth) === portrait; }",
            portrait);
        string json = await Page.EvaluateAsync<string>("""
            () => {
                const img = document.querySelector('#mediaDiv > img');
                const canvas = document.createElement('canvas');
                canvas.width = img.naturalWidth;
                canvas.height = img.naturalHeight;
                const context = canvas.getContext('2d');
                context.drawImage(img, 0, 0);
                const color = (x, y) => {
                    const [r, g, b] = context.getImageData(x, y, 1, 1).data;
                    return r > 200 && b < 60 ? 'red' : b > 200 && r < 60 ? 'blue' : `${r},${g},${b}`;
                };
                return JSON.stringify({ width: img.naturalWidth, height: img.naturalHeight,
                    top: color(canvas.width / 2 | 0, canvas.height / 8 | 0), left: color(canvas.width / 8 | 0, canvas.height / 2 | 0) });
            }
            """);
        return JsonSerializer.Deserialize<ShownPhoto>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    protected static async Task WaitForFileAsync(string path)
    {
        for (int i = 0; i < 50 && !File.Exists(path); i++) await Task.Delay(100);
        Assert.True(File.Exists(path), $"{path} doesn't exist");
    }
}
