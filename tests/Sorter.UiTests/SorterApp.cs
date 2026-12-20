using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Sorter.UiTests;

/// <summary>
/// The app started for one test in its own temporary folder, with its own config.json, sample files and port,
/// so the configuration and files of the developer's instance are never touched.
/// </summary>
public sealed class SorterApp : IAsyncDisposable
{
    private readonly Process _process;
    private readonly StreamWriter _log;

    public string Root { get; }
    public string Source { get; }
    public string Destination { get; }
    public string LogPath { get; }
    public string Url { get; }

    private SorterApp(string root, Process process, StreamWriter log, string url)
    {
        Root = root;
        Source = Path.Combine(root, "src");
        Destination = Path.Combine(root, "dst");
        LogPath = Path.Combine(root, "app.log");
        _process = process;
        _log = log;
        Url = url;
    }

    public static async Task<SorterApp> StartAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "sorter-ui-" + Path.GetRandomFileName());
        string source = Directory.CreateDirectory(Path.Combine(root, "src")).FullName;
        string destination = Directory.CreateDirectory(Path.Combine(root, "dst")).FullName;
        foreach (string folder in SampleFiles.DestinationFolders) Directory.CreateDirectory(Path.Combine(destination, folder));
        SampleFiles.Write(source);
        WriteConfig(root, source, destination);

        string url = $"http://127.0.0.1:{FreePort()}";
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            // config.json and keybinds.json are read from and saved to the working directory
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string arg in new[] { RunOptions.SorterDll, $"--Kestrel:Endpoints:Http:Url={url}", $"--TempPath={Path.Combine(root, "Temp")}", "--OpenBrowser=false" })
            start.ArgumentList.Add(arg);
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        start.Environment["DetailedErrors"] = "true";

        if (!File.Exists(RunOptions.SorterDll)) throw new FileNotFoundException("The app isn't built", RunOptions.SorterDll);
        var log = new StreamWriter(Path.Combine(root, "app.log")) { AutoFlush = true };
        var process = Process.Start(start)!;
        process.OutputDataReceived += (_, e) => WriteLine(log, e.Data);
        process.ErrorDataReceived += (_, e) => WriteLine(log, e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        var app = new SorterApp(root, process, log, url);
        try
        {
            await app.WaitUntilRespondingAsync();
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
        return app;
    }

    private static void WriteLine(StreamWriter log, string? line)
    {
        if (line == null) return;
        lock (log) log.WriteLine(line);
    }

    private static void WriteConfig(string root, string source, string destination)
    {
        var config = new
        {
            config = new
            {
                Source = source,
                ExcludeDirsSource = Array.Empty<string>(),
                Destination = destination,
                ExcludeDirsDestination = Array.Empty<string>(),
                FilterConditions = Array.Empty<object>(),
                AllowRename = true,
                // the sample files are numbered, so the tests know which one comes next
                FileOrder = new { SortBy = "Name", Descending = false, GroupByFolder = false },
            },
        };
        File.WriteAllText(Path.Combine(root, "config.json"), JsonSerializer.Serialize(config));
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private async Task WaitUntilRespondingAsync()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < TimeSpan.FromSeconds(60))
        {
            if (_process.HasExited) throw new InvalidOperationException($"The app exited with code {_process.ExitCode}:\n{ReadLog()}");
            try
            {
                using var response = await client.GetAsync(Url);
                if (response.IsSuccessStatusCode) return;
            }
            catch (HttpRequestException) { }
            catch (TaskCanceledException) { }
            await Task.Delay(200);
        }
        throw new TimeoutException($"The app didn't respond at {Url}:\n{ReadLog()}");
    }

    public bool HasExited => _process.HasExited;

    public int ExitCode => _process.ExitCode;

    /// <summary>False when the app still runs after the timeout.</summary>
    public async Task<bool> WaitForExitAsync(TimeSpan timeout)
    {
        using var cancellation = new CancellationTokenSource(timeout);
        try
        {
            await _process.WaitForExitAsync(cancellation.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    public string ReadLog()
    {
        lock (_log) return File.ReadAllText(LogPath);
    }

    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync();
        }
        _process.Dispose();
        lock (_log) _log.Dispose();
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Delete(Root, recursive: true);
                return;
            }
            // files can stay locked for a moment after the process ends, mostly on Windows
            catch (IOException) when (attempt < 10) { await Task.Delay(200); }
            catch (UnauthorizedAccessException) when (attempt < 10) { await Task.Delay(200); }
        }
    }
}
