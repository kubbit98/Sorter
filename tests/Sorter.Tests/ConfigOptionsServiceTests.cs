using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sorter.Data;

namespace Sorter.Tests;

public class ConfigOptionsServiceTests
{
    private readonly TestOptionsMonitor<ConfigOptions> _configMonitor = new(new ConfigOptions { Source = "/a", Destination = "/b" });
    private readonly TestOptionsMonitor<KeyBindsOptions> _keyBindsMonitor = new(new KeyBindsOptions());
    private readonly ConfigOptionsService _service;

    public ConfigOptionsServiceTests()
    {
        _service = CreateService(_configMonitor);
    }

    private ConfigOptionsService CreateService(IOptionsMonitor<ConfigOptions> configMonitor) => new(
        new DestinationDFP(null, NullLogger.Instance),
        new SourceDFP(null, NullLogger.Instance),
        configMonitor,
        _keyBindsMonitor,
        new ConfigurationBuilder().Build());

    [Fact]
    public async Task WaitUntilApplied_ReturnsAsSoonAsMonitorHasTheValues()
    {
        var saved = new ConfigOptions { Source = "/a", Destination = "/b" };

        Assert.True(await _service.WaitUntilAppliedAsync(saved, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task WaitUntilApplied_WaitsForTheMonitorToReload()
    {
        // reloads on the second read instead of after a delay, a busy thread pool on CI made the delay unreliable
        var monitor = new ReloadingOptionsMonitor<ConfigOptions>(
            new ConfigOptions { Source = "/a", Destination = "/b" },
            new ConfigOptions { Source = "/new", Destination = "/b" });
        var saved = new ConfigOptions { Source = "/new", Destination = "/b" };

        Assert.True(await CreateService(monitor).WaitUntilAppliedAsync(saved, TimeSpan.FromSeconds(5)));
        Assert.True(monitor.Reads > 1);
    }

    [Fact]
    public async Task WaitUntilApplied_GivesUpAfterTimeoutInsteadOfHanging()
    {
        var saved = new ConfigOptions { Source = "/never", Destination = "/b" };
        var stopwatch = Stopwatch.StartNew();

        Assert.False(await _service.WaitUntilAppliedAsync(saved, TimeSpan.FromMilliseconds(200)));
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task WaitUntilApplied_ForKeyBinds_ComparesBindings()
    {
        var saved = new KeyBindsOptions { KeyBinds = new() { ["a"] = "/folder" } };

        Assert.False(await _service.WaitUntilAppliedAsync(saved, TimeSpan.FromMilliseconds(100)));
        _keyBindsMonitor.CurrentValue = new KeyBindsOptions { KeyBinds = new() { ["a"] = "/folder" } };
        Assert.True(await _service.WaitUntilAppliedAsync(saved, TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public async Task WaitUntilApplied_ComparesFilterConditions()
    {
        var saved = new ConfigOptions
        {
            Source = "/a",
            Destination = "/b",
            FilterConditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.MatchesNone, Values = ["*test*"] }]
        };

        Assert.False(await _service.WaitUntilAppliedAsync(saved, TimeSpan.FromMilliseconds(100)));
        _configMonitor.CurrentValue = new ConfigOptions
        {
            Source = "/a",
            Destination = "/b",
            FilterConditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.MatchesNone, Values = ["*test*"] }]
        };
        Assert.True(await _service.WaitUntilAppliedAsync(saved, TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public async Task WaitUntilApplied_ComparesFileOrder()
    {
        var saved = new ConfigOptions
        {
            Source = "/a",
            Destination = "/b",
            FileOrder = new FileOrder { SortBy = FileSortKey.Size, Descending = true, GroupByFolder = false }
        };

        Assert.False(await _service.WaitUntilAppliedAsync(saved, TimeSpan.FromMilliseconds(100)));
        _configMonitor.CurrentValue = new ConfigOptions
        {
            Source = "/a",
            Destination = "/b",
            FileOrder = new FileOrder { SortBy = FileSortKey.Size, Descending = true, GroupByFolder = false }
        };
        Assert.True(await _service.WaitUntilAppliedAsync(saved, TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public async Task WaitUntilApplied_MissingFileOrderEqualsDefault()
    {
        var saved = new ConfigOptions { Source = "/a", Destination = "/b", FileOrder = new FileOrder() };

        Assert.True(await _service.WaitUntilAppliedAsync(saved, TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public async Task WaitUntilApplied_ComparesThumbnailMaxSize()
    {
        var saved = new ConfigOptions { Source = "/a", Destination = "/b", ThumbnailMaxSize = 2000 };

        Assert.False(await _service.WaitUntilAppliedAsync(saved, TimeSpan.FromMilliseconds(100)));
        _configMonitor.CurrentValue = new ConfigOptions { Source = "/a", Destination = "/b", ThumbnailMaxSize = 2000 };
        Assert.True(await _service.WaitUntilAppliedAsync(saved, TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public async Task WaitUntilApplied_MissingThumbnailMaxSizeEqualsDefault()
    {
        var saved = new ConfigOptions { Source = "/a", Destination = "/b", ThumbnailMaxSize = ConfigOptions.DefaultThumbnailMaxSize };

        Assert.True(await _service.WaitUntilAppliedAsync(saved, TimeSpan.FromMilliseconds(100)));
    }

    private sealed class ReloadingOptionsMonitor<T>(T stale, T reloaded) : IOptionsMonitor<T>
    {
        private int _reads;

        public int Reads => Volatile.Read(ref _reads);
        public T CurrentValue => Interlocked.Increment(ref _reads) == 1 ? stale : reloaded;
        public T Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
