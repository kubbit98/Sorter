using System.Globalization;

namespace Sorter.Data;

public readonly record struct GeoPoint(double Latitude, double Longitude);

/// <summary>Details of a file shown under the controls; a property is null when the file doesn't have it.</summary>
public sealed record MediaInfo
{
    public long Size { get; init; }
    public DateTime Modified { get; init; }
    /// <summary>As shown, after the orientation of a photo or the rotation of a video is applied.</summary>
    public int? Width { get; init; }
    public int? Height { get; init; }
    public TimeSpan? Duration { get; init; }
    public DateTime? Taken { get; init; }
    public string? Camera { get; init; }
    public string? Lens { get; init; }
    /// <summary>Aperture, exposure time, ISO and focal length, e.g. "f/1.8 · 1/120 s · ISO 100 · 26 mm".</summary>
    public string? Exposure { get; init; }
    public GeoPoint? Location { get; init; }

    public string Summary => string.Join(" · ", new[] { Width != null && Height != null ? $"{Width}×{Height}" : null, Duration is TimeSpan d ? FormatDuration(d) : null, FormatSize(Size) }.OfType<string>());

    public string? LocationText => Location is GeoPoint p
        ? string.Create(CultureInfo.InvariantCulture, $"{p.Latitude:0.00000}, {p.Longitude:0.00000}")
        : null;

    public string? MapUrl => Location is GeoPoint p
        ? string.Create(CultureInfo.InvariantCulture, $"https://www.openstreetmap.org/?mlat={p.Latitude:0.######}&mlon={p.Longitude:0.######}#map=16/{p.Latitude:0.######}/{p.Longitude:0.######}")
        : null;

    public static string FormatDate(DateTime date) => date.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    public static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0
            ? $"{bytes} B"
            : string.Create(CultureInfo.InvariantCulture, $"{value:0.#} {units[unit]}");
    }

    public static string FormatDuration(TimeSpan duration)
    {
        // a clip shorter than a second would show as 0:00
        if (duration < TimeSpan.FromSeconds(1)) return string.Create(CultureInfo.InvariantCulture, $"{duration.TotalSeconds:0.0} s");
        return duration.TotalHours >= 1
            ? $"{(int)duration.TotalHours}:{duration.Minutes:00}:{duration.Seconds:00}"
            : $"{duration.Minutes}:{duration.Seconds:00}";
    }
}
