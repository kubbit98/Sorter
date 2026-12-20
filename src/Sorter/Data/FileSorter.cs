namespace Sorter.Data;

/// <summary>
/// Reorders the files returned by <see cref="FileScanner.ScanFiles"/>. Sort keys are read only for
/// the chosen order, so the default order doesn't touch the files at all. Files whose key can't be
/// read go last in both directions, equal keys keep the scan order.
/// </summary>
public static class FileSorter
{
    public static List<File> Sort(List<File> scannedFiles, FileOrder order)
    {
        if (order.SortBy == FileSortKey.Default) return scannedFiles;

        // the scan lists folder by folder, so the first file of a folder gives the folder's position
        Dictionary<string, int> folderRanks = [];
        // the date taken opens every file, reading in parallel hides the disk latency
        var keys = scannedFiles.AsParallel().AsOrdered().Select(file => ReadKey(file, order.SortBy)).ToArray();
        var entries = scannedFiles.Select((file, index) =>
        {
            string folder = Path.GetDirectoryName(file.PhysicalPath) ?? string.Empty;
            if (!folderRanks.TryGetValue(folder, out int rank)) folderRanks[folder] = rank = folderRanks.Count;
            return (File: file, FolderRank: order.GroupByFolder ? rank : 0, Key: keys[index]);
        }).ToList();

        var ordered = entries.OrderBy(entry => entry.FolderRank).ThenBy(entry => entry.Key is null);
        ordered = order.Descending ? ordered.ThenByDescending(entry => entry.Key) : ordered.ThenBy(entry => entry.Key);
        return ordered.Select(entry => entry.File).ToList();
    }

    private static IComparable? ReadKey(File file, FileSortKey sortBy)
    {
        if (sortBy == FileSortKey.Name) return file.NameWithExtension;
        try
        {
            if (sortBy == FileSortKey.CaptureTime)
            {
                // read by the filter already when it has a date taken condition
                return file.IsCaptureDateRead ? file.CaptureDate : CaptureDateReader.Read(file.PhysicalPath, file.NameWithExtension);
            }
            var info = new FileInfo(file.PhysicalPath);
            // a missing file reports a placeholder date instead of failing
            if (!info.Exists) return null;
            return sortBy switch
            {
                FileSortKey.CreationTime => info.CreationTimeUtc,
                FileSortKey.ModificationTime => info.LastWriteTimeUtc,
                FileSortKey.Size => info.Length,
                _ => null
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
