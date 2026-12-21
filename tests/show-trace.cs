#:package Microsoft.Playwright@1.66.1

// Opens a trace of the UI tests in Playwright's trace viewer, the newest one when no file is given:
// dotnet run tests/show-trace.cs [-- path/to/trace.zip]
string[] traces = args;
if (traces.Length == 0)
{
    var directory = new DirectoryInfo(Path.Combine("tests", "Sorter.UiTests", "TestResults", "traces"));
    var newest = directory.Exists ? directory.GetFiles("*.zip").MaxBy(f => f.LastWriteTimeUtc) : null;
    if (newest == null)
    {
        Console.Error.WriteLine($"No traces in {directory.FullName}; run it from the repository root or give a trace file");
        return 1;
    }
    Console.WriteLine($"Opening {newest.Name}");
    traces = [newest.FullName];
}
return Microsoft.Playwright.Program.Main(["show-trace", .. traces]);
