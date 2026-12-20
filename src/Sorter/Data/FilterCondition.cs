using System.IO.Enumeration;
using System.Text.Json.Serialization;

namespace Sorter.Data;

// names instead of numbers keep config.json readable and editable by hand
[JsonConverter(typeof(JsonStringEnumConverter<FilterJoin>))]
public enum FilterJoin
{
    And,
    Or
}

[JsonConverter(typeof(JsonStringEnumConverter<FilterField>))]
public enum FilterField
{
    Extension,
    /// <summary>Full file name including the extension, without the directory.</summary>
    Name,
    /// <summary>When the photo or video was taken, see <see cref="CaptureDateReader"/>.</summary>
    DateTaken,
    Modified
}

[JsonConverter(typeof(JsonStringEnumConverter<FilterOperator>))]
public enum FilterOperator
{
    MatchesAny,
    MatchesNone,
    Before,
    /// <summary>On or after the date.</summary>
    From,
    /// <summary>Both dates included.</summary>
    Between
}

/// <summary>
/// One row of the file filter, e.g. "Name MatchesNone [*test*]" or "DateTaken Between [2026-07-01, 2026-07-14]".
/// Values of the name and the extension are glob patterns ('*' and '?'), compared ignoring case,
/// values of the dates are described in <see cref="FilterDate"/>. A condition whose operator doesn't
/// suit its field, or whose dates are invalid, is never met.
/// </summary>
public class FilterCondition
{
    /// <summary>How the condition is joined with the previous one; ignored for the first condition.</summary>
    public FilterJoin Join { get; set; } = FilterJoin.And;
    public FilterField Field { get; set; } = FilterField.Extension;
    public FilterOperator Operator { get; set; } = FilterOperator.MatchesAny;
    public string[] Values { get; set; } = [];

    public static bool IsDateField(FilterField field) => field is FilterField.DateTaken or FilterField.Modified;

    public bool IsMetBy(FilterSubject file)
    {
        if (IsDateField(Field))
        {
            DateTime? date = Field == FilterField.DateTaken ? file.DateTaken : file.Modified;
            return date is { } value && FilterDate.TryGetRange(Operator, Values, out var start, out var end) && start <= value && value < end;
        }
        if (Operator is not (FilterOperator.MatchesAny or FilterOperator.MatchesNone)) return false;
        string text = Field == FilterField.Extension ? file.Extension : file.FileName;
        // null when config.json contains e.g. "Values": null
        bool matchesAny = (Values ?? []).Any(value => GlobMatches(Normalize(value), text));
        return Operator == FilterOperator.MatchesAny ? matchesAny : !matchesAny;
    }

    public bool HasSameValues(FilterCondition other) =>
        Join == other.Join && Field == other.Field && Operator == other.Operator
        && (Values ?? []).SequenceEqual(other.Values ?? []);

    public static bool HaveSameValues(IReadOnlyList<FilterCondition> first, IReadOnlyList<FilterCondition> second) =>
        first.Count == second.Count && first.Zip(second).All(pair => pair.First.HasSameValues(pair.Second));

    private string Normalize(string? value) =>
        Field == FilterField.Extension ? FileFilter.NormalizeExtension(value) : value ?? string.Empty;

    internal static bool GlobMatches(string pattern, string text)
    {
        // MatchesSimpleExpression never matches empty input, but "" and "*" should match a file without an extension
        if (text.Length == 0) return pattern.All(c => c == '*');
        return FileSystemName.MatchesSimpleExpression(pattern, text, ignoreCase: true);
    }
}
