using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

namespace Sorter.Data
{
    public class SourceDFP(string? root, ILogger logger) : DynamicFileProvider(root, logger)
    {
    }
    public class DestinationDFP(string? root, ILogger logger) : DynamicFileProvider(root, logger)
    {
    }
    public class TempDFP : DynamicFileProvider
    {
        public TempDFP(string? root, ILogger logger) : base(root, logger)
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                root = "Temp";
            }
            string path = Path.GetFullPath(root);
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
                _logger.LogInformation("Creating folder for thumbnails in {Path}", path);
            }
            else
            {
                DirectoryInfo di = new(path);
                foreach (FileInfo file in di.EnumerateFiles())
                {
                    file.Delete();
                }
                foreach (DirectoryInfo dir in di.EnumerateDirectories())
                {
                    dir.Delete(true);
                }
                _logger.LogInformation("Clearing temporary directory at {Path}", path);
            }
            UpdateProvider(path);
        }
    }
    public class DynamicFileProvider : IFileProvider
    {
        private PhysicalFileProvider? _physicalFileProvider;
        protected readonly ILogger _logger;
        public DynamicFileProvider(string? root, ILogger logger)
        {
            _physicalFileProvider = null;
            if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(Path.GetFullPath(root)))
                _physicalFileProvider = new PhysicalFileProvider(Path.GetFullPath(root));

            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public IDirectoryContents GetDirectoryContents(string subpath)
        {
            if (_physicalFileProvider != null)
            {
                return _physicalFileProvider.GetDirectoryContents(subpath);
            }
            else
            {
                return NotFoundDirectoryContents.Singleton;
            }
        }

        public IFileInfo GetFileInfo(string subpath)
        {
            try
            {
                if (_physicalFileProvider != null)
                {
                    var file = _physicalFileProvider.GetFileInfo(subpath);
                    return file.Exists && !file.IsDirectory ? new SharedFileInfo(file) : file;
                }
                else
                {
                    return new NotFoundFileInfo(subpath);
                }
            }
            catch
            {
                _logger.LogError("Exception in PhysicalFileProvider. 99% of the time it's a wrong configuration. All you have to do is set the configuration accordingly and initialize the service.");
                return new NotFoundFileInfo("FolderNotFound");
            }
        }

        public IChangeToken Watch(string filter)
        {
            if (_physicalFileProvider != null)
            {
                return _physicalFileProvider.Watch(filter);
            }
            else
            {
                return NullChangeToken.Singleton;
            }
        }
        public void UpdateProvider(string newPath)
        {
            _physicalFileProvider = new PhysicalFileProvider(newPath);
        }
    }
    /// <summary>
    /// A file served without its physical path, so the static files middleware reads it from <see cref="CreateReadStream"/>.
    /// Kestrel opens a physical path without FileShare.Delete, and on Windows a video the browser was still downloading,
    /// even one that wasn't shown any more, couldn't be moved or renamed then.
    /// </summary>
    public sealed class SharedFileInfo(IFileInfo file) : IFileInfo
    {
        public bool Exists => file.Exists;
        public long Length => file.Length;
        public string? PhysicalPath => null;
        public string Name => file.Name;
        public DateTimeOffset LastModified => file.LastModified;
        public bool IsDirectory => file.IsDirectory;
        // unbuffered like PhysicalFileInfo, the middleware copies the stream with its own buffer
        public Stream CreateReadStream() =>
            SharedFile.OpenRead(file.PhysicalPath!, bufferSize: 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
    }
}
