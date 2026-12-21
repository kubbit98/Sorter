using System.Text.Json.Serialization;

namespace Sorter.Data
{
    public class ConfigOptions
    {
        public const string config = "config";
        public const int DefaultThumbnailMaxSize = 850;
        public const int MinThumbnailMaxSize = 200;
        public const int MaxThumbnailMaxSize = 10_000;

        public string Source { get; set; } = string.Empty;
        public string[] ExcludeDirsSource { get; set; } = [];
        public string Destination { get; set; } = string.Empty;
        public string[] ExcludeDirsDestination { get; set; } = [];
        // only read from config.json of older versions; not saved, so the first save completes the migration
        [JsonIgnore] public bool UseWhiteListInsteadOfBlackList { get; set; } = false;
        [JsonIgnore] public string[] WhiteList { get; set; } = [];
        [JsonIgnore] public string[] BlackList { get; set; } = [];
        /// <summary>
        /// Null when config.json has no conditions. The configuration binder can't tell an empty list
        /// from a missing one, so both fall back to the extension lists above (written by older versions).
        /// </summary>
        public FilterCondition[]? FilterConditions { get; set; }
        public bool AllowRename { get; set; } = true;
        public FileOrder? FileOrder { get; set; }
        /// <summary>Longer side of the generated thumbnails in pixels, null when config.json has none.</summary>
        public int? ThumbnailMaxSize { get; set; }

        public IReadOnlyList<FilterCondition> GetFilterConditions() =>
            FilterConditions is { Length: > 0 } conditions
                // null entries are possible in hand-edited config.json
                ? conditions.Where(condition => condition is not null).ToArray()
                : FileFilter.FromExtensionLists(UseWhiteListInsteadOfBlackList, WhiteList ?? [], BlackList ?? []);

        /// <summary>The default order when config.json has none, e.g. written by older versions.</summary>
        public FileOrder GetFileOrder() => FileOrder ?? new FileOrder();

        /// <summary>The default when config.json has none; values out of range (hand-edited config.json) are clamped.</summary>
        public int GetThumbnailMaxSize() =>
            ThumbnailMaxSize is int size ? Math.Clamp(size, MinThumbnailMaxSize, MaxThumbnailMaxSize) : DefaultThumbnailMaxSize;
    }
}
