using Sorter.Data;

namespace Sorter.Tests;

public class FileFilterDateTests : IDisposable
{
    private readonly TempDirectory _root = new();

    public void Dispose() => _root.Dispose();

    private static FilterCondition Date(FilterField field, FilterOperator op, params string[] values) =>
        new() { Field = field, Operator = op, Values = values };

    // a text file has no metadata, so its date taken comes from the name
    private string Taken(string date) => _root.CreateFile($"IMG_{date}.txt");

    private string Modified(string name, DateTime modified)
    {
        string path = _root.CreateFile(name);
        System.IO.File.SetLastWriteTime(path, modified);
        return path;
    }

    [Theory]
    [InlineData("20260630_235959", false)]
    [InlineData("20260701_000000", true)]
    [InlineData("20260714_235959", true)]
    [InlineData("20260715_000000", false)]
    public void DateTakenBetween_IncludesBothDays(string date, bool expected)
    {
        var filter = new FileFilter([Date(FilterField.DateTaken, FilterOperator.Between, "2026-07-01", "2026-07-14")]);

        Assert.Equal(expected, filter.IsAllowed(Taken(date)));
    }

    [Theory]
    [InlineData("20260714_182959", true)]
    [InlineData("20260714_183000", false)]
    public void DateTakenBefore_ExcludesTheGivenMinute(string date, bool expected)
    {
        var filter = new FileFilter([Date(FilterField.DateTaken, FilterOperator.Before, "2026-07-14 18:30")]);

        Assert.Equal(expected, filter.IsAllowed(Taken(date)));
    }

    [Theory]
    [InlineData("20260714_182959", false)]
    [InlineData("20260714_183000", true)]
    public void DateTakenFrom_IncludesTheGivenMinute(string date, bool expected)
    {
        var filter = new FileFilter([Date(FilterField.DateTaken, FilterOperator.From, "2026-07-14 18:30")]);

        Assert.Equal(expected, filter.IsAllowed(Taken(date)));
    }

    [Fact]
    public void Modified_UsesTheModificationDate()
    {
        var filter = new FileFilter([Date(FilterField.Modified, FilterOperator.From, "2026-07-14")]);

        Assert.True(filter.IsAllowed(Modified("new.txt", new DateTime(2026, 7, 14, 0, 0, 1))));
        Assert.False(filter.IsAllowed(Modified("old.txt", new DateTime(2026, 7, 13, 23, 59, 59))));
    }

    [Fact]
    public void DateTaken_WithoutMetadataOrDateInName_FallsBackToModificationDate()
    {
        var filter = new FileFilter([Date(FilterField.DateTaken, FilterOperator.Before, "2020-01-01")]);

        Assert.True(filter.IsAllowed(Modified("notes.txt", new DateTime(2019, 5, 1))));
    }

    [Fact]
    public void MissingFile_DoesNotMeetDateConditions()
    {
        string missing = _root.Combine("missing.txt");

        Assert.False(new FileFilter([Date(FilterField.Modified, FilterOperator.Before, "9999-12-31")]).IsAllowed(missing));
        Assert.False(new FileFilter([Date(FilterField.DateTaken, FilterOperator.From, "0001-01-01")]).IsAllowed(missing));
    }

    [Theory]
    [InlineData(FilterOperator.Between, new string[] { "2026-07-14" })]
    [InlineData(FilterOperator.Between, new string[] { "2026-07-14", "2026-07-01" })]
    [InlineData(FilterOperator.From, new string[] { "14.07.2026" })]
    [InlineData(FilterOperator.MatchesAny, new string[] { "2026-07-14" })]
    public void InvalidDateCondition_IsNeverMet(FilterOperator op, string[] values)
    {
        var filter = new FileFilter([Date(FilterField.DateTaken, op, values)]);

        Assert.False(filter.IsAllowed(Taken("20260710_120000")));
    }

    [Fact]
    public void DateOperatorOnName_IsNeverMet()
    {
        var filter = new FileFilter([new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Before, Values = ["2026-07-14"] }]);

        Assert.False(filter.IsAllowed("a.jpg"));
    }

    [Fact]
    public void ReadsFileDates_OnlyWithDateConditions()
    {
        Assert.False(FileFilter.AllowAll.ReadsFileDates);
        Assert.False(new FileFilter([new FilterCondition { Field = FilterField.Name, Values = ["*"] }]).ReadsFileDates);
        Assert.True(new FileFilter([Date(FilterField.Modified, FilterOperator.Before, "2026-07-14")]).ReadsFileDates);
    }

    [Fact]
    public void DateCondition_RoundTripsThroughJson()
    {
        var condition = Date(FilterField.DateTaken, FilterOperator.Between, "2026-07-01", "2026-07-14 18:30");

        string json = System.Text.Json.JsonSerializer.Serialize(condition);
        var read = System.Text.Json.JsonSerializer.Deserialize<FilterCondition>(json)!;

        Assert.Contains("\"DateTaken\"", json);
        Assert.Contains("\"Between\"", json);
        Assert.True(read.HasSameValues(condition));
    }
}
