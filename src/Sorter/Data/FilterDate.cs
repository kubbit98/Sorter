using System.Globalization;

namespace Sorter.Data;

/// <summary>
/// Dates typed in the file filter: <c>2026-07-14</c>, <c>2026-07-14 18:30</c> or <c>2026-07-14 18:30:15</c>,
/// local time. A value covers the whole unit it names, so a date without a time is the whole day.
/// </summary>
public static class FilterDate
{
    public const string Format = "YYYY-MM-DD HH:mm";

    private static readonly (string Format, TimeSpan Unit)[] s_formats =
    [
        ("yyyy-MM-dd", TimeSpan.FromDays(1)),
        ("yyyy-MM-dd H:mm", TimeSpan.FromMinutes(1)),
        ("yyyy-MM-dd H:mm:ss", TimeSpan.FromSeconds(1)),
    ];

    /// <param name="start">First moment the value covers.</param>
    /// <param name="end">First moment after it.</param>
    public static bool TryParse(string? text, out DateTime start, out DateTime end)
    {
        string trimmed = (text ?? string.Empty).Trim();
        foreach (var (format, unit) in s_formats)
        {
            if (DateTime.TryParseExact(trimmed, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out start))
            {
                end = start.AddTicks(Math.Min(unit.Ticks, (DateTime.MaxValue - start).Ticks));
                return true;
            }
        }
        start = end = default;
        return false;
    }

    /// <summary>
    /// The dates a date operator lets through, from <paramref name="start"/> up to but excluding <paramref name="end"/>.
    /// Fails for missing or invalid values and for a range whose end comes before its start.
    /// </summary>
    public static bool TryGetRange(FilterOperator op, IReadOnlyList<string>? values, out DateTime start, out DateTime end)
    {
        start = DateTime.MinValue;
        end = DateTime.MaxValue;
        values ??= [];
        switch (op)
        {
            case FilterOperator.Before when values.Count >= 1 && TryParse(values[0], out end, out _):
            case FilterOperator.From when values.Count >= 1 && TryParse(values[0], out start, out _):
                return true;
            case FilterOperator.Between when values.Count >= 2 && TryParse(values[0], out start, out _) && TryParse(values[1], out _, out end):
                return start < end;
            default:
                start = end = default;
                return false;
        }
    }
}
