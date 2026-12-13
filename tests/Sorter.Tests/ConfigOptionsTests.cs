using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Sorter.Data;

namespace Sorter.Tests;

public class ConfigOptionsTests
{
    private static ConfigOptions Bind(string json)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json)))
            .Build();
        return configuration.GetSection(ConfigOptions.config).Get<ConfigOptions>() ?? new ConfigOptions();
    }

    private static void AssertSameConditions(IReadOnlyList<FilterCondition> expected, IReadOnlyList<FilterCondition> actual) =>
        Assert.True(FilterCondition.HaveSameValues(expected, actual),
            $"Expected {JsonSerializer.Serialize(expected)}, got {JsonSerializer.Serialize(actual)}");

    [Fact]
    public void WithoutConditions_LegacyWhiteListIsMigrated()
    {
        var options = Bind("""{"config": {"UseWhiteListInsteadOfBlackList": true, "WhiteList": ["jpg", "png"], "BlackList": ["mp4"]}}""");

        AssertSameConditions(
            [new FilterCondition { Field = FilterField.Extension, Operator = FilterOperator.MatchesAny, Values = ["jpg", "png"] }],
            options.GetFilterConditions());
    }

    [Fact]
    public void WithoutConditions_LegacyBlackListIsMigrated()
    {
        var options = Bind("""{"config": {"WhiteList": ["jpg"], "BlackList": ["mp4"]}}""");

        AssertSameConditions(
            [new FilterCondition { Field = FilterField.Extension, Operator = FilterOperator.MatchesNone, Values = ["mp4"] }],
            options.GetFilterConditions());
    }

    [Fact]
    public void DefaultLegacyConfig_GivesNoConditions()
    {
        var options = Bind("""{"config": {"UseWhiteListInsteadOfBlackList": false, "WhiteList": ["jpg"], "BlackList": []}}""");

        Assert.Empty(options.GetFilterConditions());
    }

    [Fact]
    public void EmptyLegacyWhiteList_IsKeptBecauseItHidesEverything()
    {
        var options = Bind("""{"config": {"UseWhiteListInsteadOfBlackList": true, "WhiteList": []}}""");

        AssertSameConditions(
            [new FilterCondition { Field = FilterField.Extension, Operator = FilterOperator.MatchesAny, Values = [] }],
            options.GetFilterConditions());
        Assert.False(new FileFilter(options.GetFilterConditions()).IsAllowed("a.jpg"));
    }

    [Fact]
    public void Conditions_TakePrecedenceOverLegacyLists()
    {
        var options = Bind("""
            {"config": {
                "UseWhiteListInsteadOfBlackList": true, "WhiteList": ["jpg"],
                "FilterConditions": [
                    {"Field": "Extension", "Operator": "MatchesNone", "Values": ["txt"]},
                    {"Join": "Or", "Field": "Name", "Operator": "MatchesAny", "Values": ["README*"]}
                ]}}
            """);

        AssertSameConditions(
            [
                new FilterCondition { Field = FilterField.Extension, Operator = FilterOperator.MatchesNone, Values = ["txt"] },
                new FilterCondition { Join = FilterJoin.Or, Field = FilterField.Name, Operator = FilterOperator.MatchesAny, Values = ["README*"] }
            ],
            options.GetFilterConditions());
    }

    [Fact]
    public void EmptyConditions_AllowEverythingWhenLegacyListsAreMissing()
    {
        var options = Bind("""{"config": {"FilterConditions": []}}""");

        var filter = new FileFilter(options.GetFilterConditions());
        Assert.True(filter.IsAllowed("a.jpg"));
        Assert.True(filter.IsAllowed("noextension"));
    }

    [Fact]
    public void NumericEnumValues_AreAccepted()
    {
        var options = Bind("""{"config": {"FilterConditions": [{"Join": 1, "Field": 1, "Operator": 1, "Values": ["*test*"]}]}}""");

        AssertSameConditions(
            [new FilterCondition { Join = FilterJoin.Or, Field = FilterField.Name, Operator = FilterOperator.MatchesNone, Values = ["*test*"] }],
            options.GetFilterConditions());
    }

    [Fact]
    public void SavedConditions_AreReadBackWithEnumsAsNames()
    {
        var saved = new ConfigOptions
        {
            FilterConditions =
            [
                new FilterCondition { Field = FilterField.Extension, Operator = FilterOperator.MatchesAny, Values = ["jpg", ""] },
                new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.MatchesNone, Values = ["*test*"] }
            ]
        };

        // same format as ConfigOptionsService.SaveOptions
        string json = string.Concat("{\"config\": ", JsonSerializer.Serialize(saved), "}");

        Assert.Contains("\"MatchesNone\"", json);
        AssertSameConditions(saved.GetFilterConditions(), Bind(json).GetFilterConditions());
    }

    [Fact]
    public void LegacyLists_AreNotSaved()
    {
        string json = JsonSerializer.Serialize(new ConfigOptions { UseWhiteListInsteadOfBlackList = true, WhiteList = ["jpg"], BlackList = ["mp4"] });

        Assert.DoesNotContain("UseWhiteListInsteadOfBlackList", json);
        Assert.DoesNotContain("WhiteList", json);
        Assert.DoesNotContain("BlackList", json);
    }

    [Fact]
    public void NullConditionEntries_AreSkipped()
    {
        var options = new ConfigOptions { FilterConditions = [null!, new FilterCondition { Values = ["jpg"] }] };

        AssertSameConditions([new FilterCondition { Values = ["jpg"] }], options.GetFilterConditions());
    }

    [Fact]
    public void MissingFileOrder_IsTheDefaultOrder()
    {
        var order = Bind("""{"config": {"Source": "/a"}}""").GetFileOrder();

        Assert.True(order.HasSameValues(new FileOrder()));
        Assert.Equal(FileSortKey.Default, order.SortBy);
    }

    [Fact]
    public void SavedFileOrder_IsReadBackWithSortKeyAsName()
    {
        var saved = new ConfigOptions { FileOrder = new FileOrder { SortBy = FileSortKey.ModificationTime, Descending = true, GroupByFolder = false } };

        string json = string.Concat("{\"config\": ", JsonSerializer.Serialize(saved), "}");

        Assert.Contains("\"ModificationTime\"", json);
        Assert.True(saved.GetFileOrder().HasSameValues(Bind(json).GetFileOrder()));
    }

    [Fact]
    public void MissingThumbnailMaxSize_IsTheDefault()
    {
        Assert.Equal(850, Bind("""{"config": {"Source": "/a"}}""").GetThumbnailMaxSize());
    }

    [Theory]
    [InlineData(10, ConfigOptions.MinThumbnailMaxSize)]
    [InlineData(-1, ConfigOptions.MinThumbnailMaxSize)]
    [InlineData(1_000_000, ConfigOptions.MaxThumbnailMaxSize)]
    [InlineData(2400, 2400)]
    public void ThumbnailMaxSize_IsClampedToTheAllowedRange(int configured, int expected)
    {
        Assert.Equal(expected, new ConfigOptions { ThumbnailMaxSize = configured }.GetThumbnailMaxSize());
    }

    [Fact]
    public void SavedThumbnailMaxSize_IsReadBack()
    {
        var saved = new ConfigOptions { ThumbnailMaxSize = 3000 };

        string json = string.Concat("{\"config\": ", JsonSerializer.Serialize(saved), "}");

        Assert.Equal(3000, Bind(json).GetThumbnailMaxSize());
    }
}
