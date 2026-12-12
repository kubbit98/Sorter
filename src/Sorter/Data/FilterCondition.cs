using System.IO.Enumeration;

namespace Sorter.Data;

public enum FilterJoin
{
    And,
    Or
}

public enum FilterField
{
    Extension,
    /// <summary>Full file name including the extension, without the directory.</summary>
    Name
}

public enum FilterOperator
{
    MatchesAny,
    MatchesNone
}

/// <summary>
/// One row of the file filter, e.g. "Name MatchesNone [*test*]".
/// Values are glob patterns ('*' and '?'), compared ignoring case.
/// </summary>
public class FilterCondition
{
    /// <summary>How the condition is joined with the previous one; ignored for the first condition.</summary>
    public FilterJoin Join { get; set; } = FilterJoin.And;
    public FilterField Field { get; set; } = FilterField.Extension;
    public FilterOperator Operator { get; set; } = FilterOperator.MatchesAny;
    public string[] Values { get; set; } = [];

    public bool IsMetBy(string fileName, string extension)
    {
        string text = Field == FilterField.Extension ? extension : fileName;
        // null when config.json contains e.g. "Values": null
        bool matchesAny = (Values ?? []).Any(value => GlobMatches(Normalize(value), text));
        return Operator == FilterOperator.MatchesAny ? matchesAny : !matchesAny;
    }

    private string Normalize(string? value) =>
        Field == FilterField.Extension ? FileFilter.NormalizeExtension(value) : value ?? string.Empty;

    internal static bool GlobMatches(string pattern, string text)
    {
        // MatchesSimpleExpression never matches empty input, but "" and "*" should match a file without an extension
        if (text.Length == 0) return pattern.All(c => c == '*');
        return FileSystemName.MatchesSimpleExpression(pattern, text, ignoreCase: true);
    }
}
