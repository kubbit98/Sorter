using System.Reflection;
using Sorter.UiTests;

[assembly: AssemblyFixture(typeof(BrowserFixture))]
// one test at a time, so a visible run shows a single window and the tests' apps don't compete
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace Sorter.UiTests;

/// <summary>
/// Run options from environment variables: HEADED=1 shows the browser window, SLOWMO=ms waits before each action
/// (400 by default with a window), TRACE=1 keeps the traces of passed tests too.
/// </summary>
public static class RunOptions
{
    public static bool Headed { get; } = IsSet("HEADED");
    public static bool KeepAllTraces { get; } = IsSet("TRACE");
    public static float SlowMo { get; } = float.TryParse(Environment.GetEnvironmentVariable("SLOWMO"), out float ms) ? ms : Headed ? 400 : 0;

    public static string TraceDirectory { get; } = Metadata("TraceDirectory");
    public static string SorterDll { get; } = Metadata("SorterDll");

    private static bool IsSet(string name) => Environment.GetEnvironmentVariable(name) is "1" or "true" or "yes";

    private static string Metadata(string key) => Path.GetFullPath(typeof(RunOptions).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == key).Value!);
}

public sealed class BrowserFixture : IAsyncLifetime
{
    private IPlaywright? _playwright;

    public IBrowser Browser { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        // downloads Chromium on the first run only
        int exitCode = Microsoft.Playwright.Program.Main(["install", "chromium"]);
        if (exitCode != 0) throw new InvalidOperationException($"Installing Chromium for Playwright failed with exit code {exitCode}");
        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync(new()
        {
            Headless = !RunOptions.Headed,
            SlowMo = RunOptions.SlowMo,
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (Browser != null) await Browser.DisposeAsync();
        _playwright?.Dispose();
    }
}
