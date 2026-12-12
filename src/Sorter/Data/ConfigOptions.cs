namespace Sorter.Data
{
    public class ConfigOptions
    {
        public const string config = "config";

        public string Source { get; set; } = string.Empty;
        public string[] ExcludeDirsSource { get; set; } = [];
        public string Destination { get; set; } = string.Empty;
        public string[] ExcludeDirsDestination { get; set; } = [];
        public bool UseWhiteListInsteadOfBlackList { get; set; } = false;
        public string[] WhiteList { get; set; } = [];
        public string[] BlackList { get; set; } = [];
        /// <summary>
        /// Null when config.json has no conditions. The configuration binder can't tell an empty list
        /// from a missing one, so both fall back to the extension lists above (written by older versions).
        /// </summary>
        public FilterCondition[]? FilterConditions { get; set; }
        public bool AllowRename { get; set; } = true;

        public IReadOnlyList<FilterCondition> GetFilterConditions() =>
            FilterConditions is { Length: > 0 } conditions
                // null entries are possible in hand-edited config.json
                ? conditions.Where(condition => condition is not null).ToArray()
                : [FileFilter.FromExtensionList(UseWhiteListInsteadOfBlackList, WhiteList ?? [], BlackList ?? [])];
    }
}
