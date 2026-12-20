using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sorter.Data;

namespace Sorter.Tests;

public class DynamicFileProviderTests : IDisposable
{
    private const string Content = "0123456789 a video the browser is still downloading";
    private readonly TempDirectory _root = new();
    private readonly SourceDFP _provider;
    private readonly string _path;

    public DynamicFileProviderTests()
    {
        _path = _root.CreateFile("src/clip.mp4", Content);
        Directory.CreateDirectory(_root.Combine("dst"));
        _provider = new SourceDFP(_root.Combine("src"), NullLogger.Instance);
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public void ServedFile_HasNoPhysicalPathAndTheDetailsOfTheFile()
    {
        var file = _provider.GetFileInfo("/clip.mp4");
        var onDisk = new FileInfo(_path);

        // with a physical path Kestrel would open the file itself, without FileShare.Delete
        Assert.Null(file.PhysicalPath);
        Assert.True(file.Exists);
        Assert.False(file.IsDirectory);
        Assert.Equal("clip.mp4", file.Name);
        Assert.Equal(onDisk.Length, file.Length);
        Assert.Equal(new DateTimeOffset(onDisk.LastWriteTimeUtc), file.LastModified);
    }

    [Fact]
    public void MissingFilesAndFolders_AreLeftAsTheyAre()
    {
        Assert.False(_provider.GetFileInfo("/missing.mp4").Exists);
        Assert.IsNotType<SharedFileInfo>(_provider.GetFileInfo("/"));
    }

    [Theory]
    [InlineData("dst/clip.mp4")]
    [InlineData("src/renamed.mp4")]
    public void ServedFile_CanBeMovedOrRenamedWhileItIsRead(string target)
    {
        using var stream = _provider.GetFileInfo("/clip.mp4").CreateReadStream();
        var start = new byte[4];
        stream.ReadExactly(start);

        System.IO.File.Move(_path, _root.Combine(target));

        Assert.Equal(Content, Encoding.UTF8.GetString(start) + new StreamReader(stream).ReadToEnd());
        Assert.True(System.IO.File.Exists(_root.Combine(target)));
    }

    // the cause of "The process cannot access the file because it is being used by another process"
    [Fact]
    public void FileOpenedTheWayKestrelDoes_CantBeMovedOnWindows()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

        Assert.Throws<IOException>(() => System.IO.File.Move(_path, _root.Combine("dst/clip.mp4")));
    }

    [Fact]
    public void SharedFile_CanBeDeletedWhileItIsRead()
    {
        using var stream = SharedFile.OpenRead(_path);

        System.IO.File.Delete(_path);

        Assert.Equal(Content, new StreamReader(stream).ReadToEnd());
    }

    [Theory]
    [InlineData(null, 200, Content)]
    [InlineData("bytes=2-5", 206, "2345")]
    [InlineData("bytes=11-", 206, "a video the browser is still downloading")]
    public async Task StaticFiles_ServeTheWholeFileAndRanges(string? range, int status, string expected)
    {
        var middleware = new StaticFileMiddleware(_ => Task.CompletedTask, new FakeEnvironment(),
            Options.Create(new StaticFileOptions { FileProvider = _provider }), NullLoggerFactory.Instance);
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/clip.mp4";
        if (range != null) context.Request.Headers.Range = range;
        var body = new MemoryStream();
        context.Response.Body = body;

        await middleware.Invoke(context);

        Assert.Equal(status, context.Response.StatusCode);
        Assert.Equal(expected, Encoding.UTF8.GetString(body.ToArray()));
        // the file is closed once it's sent
        System.IO.File.Move(_path, _root.Combine("dst/clip.mp4"));
    }

    private sealed class FakeEnvironment : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ApplicationName { get; set; } = "Sorter.Tests";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "Development";
    }
}
