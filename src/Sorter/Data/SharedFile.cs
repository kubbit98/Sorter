namespace Sorter.Data;

public static class SharedFile
{
    /// <summary>
    /// Opens a file for reading so that meanwhile it can still be moved, renamed or deleted, on Windows too.
    /// </summary>
    public static FileStream OpenRead(string path, int bufferSize = 4096, FileOptions options = FileOptions.None) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize, options);
}
