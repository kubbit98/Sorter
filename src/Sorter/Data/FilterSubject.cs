namespace Sorter.Data;

/// <summary>
/// A file checked by the filter. Its dates are read on first use only, so a filter without date
/// conditions, or one that fails on the name first, doesn't open the file.
/// </summary>
public sealed class FilterSubject(string path)
{
    private DateTime? _dateTaken, _modified;
    private bool _dateTakenRead, _modifiedRead;

    public string FullPath { get; } = path;
    /// <summary>File name with extension, without the directory.</summary>
    public string FileName { get; } = Path.GetFileName(path);
    /// <summary>Without the dot.</summary>
    public string Extension { get; } = Path.GetExtension(path).TrimStart('.');

    /// <summary>See <see cref="CaptureDateReader"/>; null when the file can't be read.</summary>
    public DateTime? DateTaken
    {
        get
        {
            if (!_dateTakenRead) (_dateTaken, _dateTakenRead) = (ReadSafely(() => CaptureDateReader.Read(FullPath, FileName)), true);
            return _dateTaken;
        }
    }

    /// <summary>Whether a condition needed <see cref="DateTaken"/>, so it can be passed on without reading it again.</summary>
    public bool IsDateTakenRead => _dateTakenRead;

    /// <summary>Local time; null when the file can't be read.</summary>
    public DateTime? Modified
    {
        get
        {
            if (!_modifiedRead) (_modified, _modifiedRead) = (ReadSafely(ReadModified), true);
            return _modified;
        }
    }

    private DateTime? ReadModified()
    {
        var info = new FileInfo(FullPath);
        // a missing file reports a placeholder date instead of failing
        return info.Exists ? info.LastWriteTimeUtc.ToLocalTime() : null;
    }

    private static DateTime? ReadSafely(Func<DateTime?> read)
    {
        try
        {
            return read();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
