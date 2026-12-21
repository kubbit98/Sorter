namespace Sorter.Data;

/// <summary>
/// Decides which source files are listed. AND binds tighter than OR, so "A and B or C" means "(A and B) or C".
/// No conditions means everything is listed.
/// </summary>
public class FileFilter
{
    private static readonly string[] s_alwaysExcluded = ["ds_store"];

    private readonly IReadOnlyList<FilterCondition> _conditions;

    public static FileFilter AllowAll { get; } = new([]);

    public FileFilter(IEnumerable<FilterCondition> conditions)
    {
        _conditions = conditions.ToList();
    }

    /// <summary>File extensions are compared without the dot, so ".jpg" typed by the user means "jpg".</summary>
    public static string NormalizeExtension(string? extension) => (extension ?? string.Empty).Trim().TrimStart('.');

    /// <summary>
    /// Conditions equivalent to the old extension white/black list settings. An empty black list gives no conditions,
    /// so the default old config shows up as an empty filter, not as a condition without values.
    /// </summary>
    public static FilterCondition[] FromExtensionLists(bool useWhiteList, IEnumerable<string> whiteList, IEnumerable<string> blackList)
    {
        string[] values = (useWhiteList ? whiteList : blackList).ToArray();
        if (!useWhiteList && values.Length == 0) return [];
        return [new FilterCondition
        {
            Field = FilterField.Extension,
            Operator = useWhiteList ? FilterOperator.MatchesAny : FilterOperator.MatchesNone,
            Values = values
        }];
    }

    /// <summary>The file is opened by these conditions, which is much slower than checking its name.</summary>
    public bool ReadsFileDates => _conditions.Any(condition => FilterCondition.IsDateField(condition.Field));

    /// <param name="path">Path of the file; its name alone is enough when there are no date conditions.</param>
    public bool IsAllowed(string path) => IsAllowed(new FilterSubject(path));

    public bool IsAllowed(FilterSubject file)
    {
        if (s_alwaysExcluded.Contains(file.Extension, StringComparer.OrdinalIgnoreCase)) return false;
        if (_conditions.Count == 0) return true;

        bool groupMet = true;
        for (int i = 0; i < _conditions.Count; i++)
        {
            FilterCondition condition = _conditions[i];
            if (i > 0 && condition.Join == FilterJoin.Or)
            {
                if (groupMet) return true;
                groupMet = true;
            }
            groupMet = groupMet && condition.IsMetBy(file);
        }
        return groupMet;
    }
}
