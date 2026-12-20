using Microsoft.Extensions.Logging.Abstractions;
using Sorter.Data;

namespace Sorter.Tests;

public class FileSorterTests : IDisposable
{
    private readonly TempDirectory _root = new();
    private readonly FileScanner _scanner = new(NullLogger<FileScanner>.Instance);
    private static readonly DateTime s_baseTime = new(2024, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _root.Dispose();

    private void CreateFile(string relativePath, int size = 1, int modifiedMinutes = 0)
    {
        string path = _root.CreateFile(relativePath, new string('x', size));
        System.IO.File.SetLastWriteTimeUtc(path, s_baseTime.AddMinutes(modifiedMinutes));
    }

    private List<string> SortedNames(FileSortKey sortBy, bool descending = false, bool groupByFolder = true) =>
        SortedFiles(new FileOrder { SortBy = sortBy, Descending = descending, GroupByFolder = groupByFolder })
            .Select(f => f.NameWithExtension).ToList();

    private List<Sorter.Data.File> SortedFiles(FileOrder order) =>
        FileSorter.Sort(_scanner.ScanFiles(_root.Combine("src"), [], FileFilter.AllowAll), order);

    [Fact]
    public void Default_KeepsTheScanOrder()
    {
        CreateFile("src/b.txt");
        CreateFile("src/a/c.txt");
        var scanned = _scanner.ScanFiles(_root.Combine("src"), [], FileFilter.AllowAll);

        Assert.Same(scanned, FileSorter.Sort(scanned, new FileOrder { Descending = true, GroupByFolder = false }));
    }

    [Fact]
    public void Name_Globally_IgnoresFolders()
    {
        CreateFile("src/c.txt");
        CreateFile("src/sub/a.txt");
        CreateFile("src/sub/d.txt");
        CreateFile("src/b.txt");

        Assert.Equal(["a.txt", "b.txt", "c.txt", "d.txt"], SortedNames(FileSortKey.Name, groupByFolder: false));
        Assert.Equal(["d.txt", "c.txt", "b.txt", "a.txt"], SortedNames(FileSortKey.Name, descending: true, groupByFolder: false));
    }

    [Fact]
    public void GroupedByFolder_FoldersKeepTheScanOrderInBothDirections()
    {
        CreateFile("src/x.txt", modifiedMinutes: 5);
        CreateFile("src/y.txt", modifiedMinutes: 1);
        CreateFile("src/a/old.txt", modifiedMinutes: 0);
        CreateFile("src/a/new.txt", modifiedMinutes: 9);
        CreateFile("src/a/deeper/mid.txt", modifiedMinutes: 3);
        CreateFile("src/b/only.txt", modifiedMinutes: 2);

        Assert.Equal(["y.txt", "x.txt", "old.txt", "new.txt", "mid.txt", "only.txt"], SortedNames(FileSortKey.ModificationTime));
        Assert.Equal(["x.txt", "y.txt", "new.txt", "old.txt", "mid.txt", "only.txt"], SortedNames(FileSortKey.ModificationTime, descending: true));
    }

    [Fact]
    public void ModificationTime_Globally_MixesFolders()
    {
        CreateFile("src/x.txt", modifiedMinutes: 5);
        CreateFile("src/a/old.txt", modifiedMinutes: 0);
        CreateFile("src/b/new.txt", modifiedMinutes: 9);

        Assert.Equal(["old.txt", "x.txt", "new.txt"], SortedNames(FileSortKey.ModificationTime, groupByFolder: false));
        Assert.Equal(["new.txt", "x.txt", "old.txt"], SortedNames(FileSortKey.ModificationTime, descending: true, groupByFolder: false));
    }

    [Fact]
    public void Size_EqualSizesKeepTheScanOrder()
    {
        CreateFile("src/big.txt", size: 30);
        CreateFile("src/sub/small.txt", size: 10);
        CreateFile("src/a.txt", size: 20);
        CreateFile("src/c.txt", size: 20);

        Assert.Equal(["small.txt", "a.txt", "c.txt", "big.txt"], SortedNames(FileSortKey.Size, groupByFolder: false));
        Assert.Equal(["big.txt", "a.txt", "c.txt", "small.txt"], SortedNames(FileSortKey.Size, descending: true, groupByFolder: false));
    }

    [Fact]
    public void CreationTime_UsesTheFileSystemCreationTime()
    {
        CreateFile("src/a.txt");
        CreateFile("src/sub/b.txt");
        CreateFile("src/c.txt");
        var scanned = _scanner.ScanFiles(_root.Combine("src"), [], FileFilter.AllowAll);
        // creation time can't be set on every platform, so the expected order comes from the file system
        var expected = scanned.OrderBy(f => System.IO.File.GetCreationTimeUtc(f.PhysicalPath)).Select(f => f.PhysicalPath);

        var sorted = FileSorter.Sort(scanned, new FileOrder { SortBy = FileSortKey.CreationTime, GroupByFolder = false });

        Assert.Equal(expected, sorted.Select(f => f.PhysicalPath));
    }

    [Fact]
    public void CaptureTime_UsesTheDateAlreadyReadByTheScan()
    {
        CreateFile("src/IMG_20240101_120000.txt");
        CreateFile("src/IMG_20240101_130000.txt");
        var scanned = _scanner.ScanFiles(_root.Combine("src"), [], FileFilter.AllowAll);
        // the opposite of the dates in the names, so only the stored dates give this order
        scanned[0].SetCaptureDate(new DateTime(2024, 1, 2));
        scanned[1].SetCaptureDate(new DateTime(2024, 1, 1));

        var sorted = FileSorter.Sort(scanned, new FileOrder { SortBy = FileSortKey.CaptureTime, GroupByFolder = false });

        Assert.Equal(["IMG_20240101_130000.txt", "IMG_20240101_120000.txt"], sorted.Select(f => f.NameWithExtension));
    }

    [Fact]
    public void CaptureTime_StoredUnreadableDate_GoesLast()
    {
        CreateFile("src/IMG_20240101_120000.txt");
        CreateFile("src/IMG_20240101_130000.txt");
        var scanned = _scanner.ScanFiles(_root.Combine("src"), [], FileFilter.AllowAll);
        scanned[0].SetCaptureDate(null);

        var sorted = FileSorter.Sort(scanned, new FileOrder { SortBy = FileSortKey.CaptureTime, GroupByFolder = false });

        Assert.Equal(["IMG_20240101_130000.txt", "IMG_20240101_120000.txt"], sorted.Select(f => f.NameWithExtension));
    }

    [Fact]
    public void CaptureTime_ComparesFileNameDatesWithLocalModificationDates()
    {
        CreateFile("src/IMG_20240101_120500.jpg", modifiedMinutes: 100);
        CreateFile("src/VID_20240101_120100.mp4", modifiedMinutes: 100);
        string notes = _root.CreateFile("src/sub/notes.txt");
        System.IO.File.SetLastWriteTimeUtc(notes, new DateTime(2024, 1, 1, 12, 3, 0, DateTimeKind.Local).ToUniversalTime());

        Assert.Equal(["VID_20240101_120100.mp4", "notes.txt", "IMG_20240101_120500.jpg"], SortedNames(FileSortKey.CaptureTime, groupByFolder: false));
        Assert.Equal(["IMG_20240101_120500.jpg", "notes.txt", "VID_20240101_120100.mp4"], SortedNames(FileSortKey.CaptureTime, descending: true, groupByFolder: false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FilesWithoutKey_GoLastInBothDirections(bool descending)
    {
        CreateFile("src/a.txt", size: 10);
        CreateFile("src/b.txt", size: 20);
        CreateFile("src/c.txt", size: 30);
        var scanned = _scanner.ScanFiles(_root.Combine("src"), [], FileFilter.AllowAll);
        System.IO.File.Delete(_root.Combine("src", "b.txt"));

        var sorted = FileSorter.Sort(scanned, new FileOrder { SortBy = FileSortKey.Size, Descending = descending });

        Assert.Equal("b.txt", sorted[^1].NameWithExtension);
    }
}
