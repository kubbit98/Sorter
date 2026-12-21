using System.Text.Json.Serialization;

namespace Sorter.Data;

[JsonConverter(typeof(JsonStringEnumConverter<FileSortKey>))]
public enum FileSortKey
{
    /// <summary>Folder by folder, as the source is scanned: files of a folder by name, then its subfolders.</summary>
    Default,
    /// <summary>Full file name including the extension, without the directory.</summary>
    Name,
    CreationTime,
    ModificationTime,
    Size,
    /// <summary>When the photo or video was taken, see <see cref="CaptureDateReader"/>.</summary>
    CaptureTime
}

/// <summary>Order in which the scanned files are handed out to the sessions.</summary>
public class FileOrder
{
    public FileSortKey SortBy { get; set; } = FileSortKey.Default;
    public bool Descending { get; set; }
    /// <summary>Sorts the files within each folder and keeps the folders in the default order.</summary>
    public bool GroupByFolder { get; set; } = true;

    public bool HasSameValues(FileOrder other) =>
        SortBy == other.SortBy && Descending == other.Descending && GroupByFolder == other.GroupByFolder;
}
