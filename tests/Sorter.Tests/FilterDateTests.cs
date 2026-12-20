using Sorter.Data;

namespace Sorter.Tests;

public class FilterDateTests
{
    [Theory]
    [InlineData("2026-07-14", "2026-07-14 00:00:00", "2026-07-15 00:00:00")]
    [InlineData(" 2026-07-14 ", "2026-07-14 00:00:00", "2026-07-15 00:00:00")]
    [InlineData("2026-07-14 18:30", "2026-07-14 18:30:00", "2026-07-14 18:31:00")]
    [InlineData("2026-07-14 8:05", "2026-07-14 08:05:00", "2026-07-14 08:06:00")]
    [InlineData("2026-07-14 18:30:15", "2026-07-14 18:30:15", "2026-07-14 18:30:16")]
    [InlineData("2026-12-31 23:59", "2026-12-31 23:59:00", "2027-01-01 00:00:00")]
    public void TryParse_CoversTheWholeUnitOfTheValue(string text, string start, string end)
    {
        Assert.True(FilterDate.TryParse(text, out var parsedStart, out var parsedEnd));
        Assert.Equal(DateTime.Parse(start), parsedStart);
        Assert.Equal(DateTime.Parse(end), parsedEnd);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-07")]
    [InlineData("2026-7-14")]
    [InlineData("14.07.2026")]
    [InlineData("2026-02-30")]
    [InlineData("2026-07-14 25:00")]
    [InlineData("2026-07-14 18")]
    [InlineData("2026-07-14T18:30")]
    public void TryParse_RejectsOtherFormats(string? text)
    {
        Assert.False(FilterDate.TryParse(text, out _, out _));
    }

    [Fact]
    public void TryParse_LastDay_DoesNotOverflow()
    {
        Assert.True(FilterDate.TryParse("9999-12-31", out _, out var end));
        Assert.Equal(DateTime.MaxValue, end);
    }

    [Fact]
    public void Before_EndsAtTheStartOfTheValue()
    {
        Assert.True(FilterDate.TryGetRange(FilterOperator.Before, ["2026-07-14"], out var start, out var end));
        Assert.Equal(DateTime.MinValue, start);
        Assert.Equal(new DateTime(2026, 7, 14), end);
    }

    [Fact]
    public void From_StartsAtTheStartOfTheValue()
    {
        Assert.True(FilterDate.TryGetRange(FilterOperator.From, ["2026-07-14 18:30"], out var start, out var end));
        Assert.Equal(new DateTime(2026, 7, 14, 18, 30, 0), start);
        Assert.Equal(DateTime.MaxValue, end);
    }

    [Fact]
    public void Between_IncludesTheWholeSecondValue()
    {
        Assert.True(FilterDate.TryGetRange(FilterOperator.Between, ["2026-07-01", "2026-07-14"], out var start, out var end));
        Assert.Equal(new DateTime(2026, 7, 1), start);
        Assert.Equal(new DateTime(2026, 7, 15), end);
    }

    [Fact]
    public void Between_TheSameDayTwice_IsThatDay()
    {
        Assert.True(FilterDate.TryGetRange(FilterOperator.Between, ["2026-07-14", "2026-07-14"], out var start, out var end));
        Assert.Equal(TimeSpan.FromDays(1), end - start);
    }

    [Theory]
    [InlineData(FilterOperator.Before)]
    [InlineData(FilterOperator.From)]
    [InlineData(FilterOperator.Between)]
    public void MissingValues_Fail(FilterOperator op)
    {
        Assert.False(FilterDate.TryGetRange(op, [], out _, out _));
        Assert.False(FilterDate.TryGetRange(op, null, out _, out _));
    }

    [Fact]
    public void Between_WithOneValue_Fails()
    {
        Assert.False(FilterDate.TryGetRange(FilterOperator.Between, ["2026-07-01"], out _, out _));
    }

    [Fact]
    public void Between_EndBeforeStart_Fails()
    {
        Assert.False(FilterDate.TryGetRange(FilterOperator.Between, ["2026-07-14", "2026-07-01"], out _, out _));
        Assert.False(FilterDate.TryGetRange(FilterOperator.Between, ["2026-07-14 12:00", "2026-07-14 11:59"], out _, out _));
    }

    [Theory]
    [InlineData(FilterOperator.MatchesAny)]
    [InlineData(FilterOperator.MatchesNone)]
    public void TextOperators_Fail(FilterOperator op)
    {
        Assert.False(FilterDate.TryGetRange(op, ["2026-07-14"], out _, out _));
    }
}
