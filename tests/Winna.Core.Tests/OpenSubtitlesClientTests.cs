using System.IO.Compression;
using System.Net;
using System.Text;
using Winna.Core.Subtitles;
using Xunit;

namespace Winna.Core.Tests;

public sealed class OpenSubtitlesClientTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "WinnaTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Search_ParsesResults()
    {
        var client = CreateClient(_ => Json(
            """
            {"data":[{"attributes":{"language":"en","release":"Example","download_count":12,
            "feature_details":{"title":"Demo Movie"},"files":[{"file_id":42}]}}]}
            """));
        var results = await client.SearchAsync("demo", "en");
        var result = Assert.Single(results);
        Assert.Equal("42", result.Id);
        Assert.Equal("Demo Movie", result.Title);
        Assert.Equal("en", result.Language);
        Assert.Equal(12, result.DownloadCount);
    }

    [Fact]
    public async Task Download_ExtractsSupportedSubtitleFromZip()
    {
        var archive = BuildZip(("nested/english.srt", "1\n00:00:00,000 --> 00:00:01,000\nHello\n"));
        var client = CreateClient(request => request.Method == HttpMethod.Post
            ? Json("""{"link":"https://example.test/file"}""")
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(archive) });
        var result = new OnlineSubtitle("OpenSubtitles", "42", "Demo", "en", null, 0);
        var path = await client.DownloadAsync(result, directory);
        Assert.True(File.Exists(path));
        Assert.EndsWith(".srt", path);
        Assert.Contains("Hello", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task Download_FlattensArchivePaths()
    {
        var archive = BuildZip(("../outside.srt", "subtitle"));
        var client = CreateClient(request => request.Method == HttpMethod.Post
            ? Json("""{"link":"https://example.test/file"}""")
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(archive) });
        var result = new OnlineSubtitle("OpenSubtitles", "7", "Demo", "en", null, 0);
        var path = await client.DownloadAsync(result, directory);
        Assert.Equal(directory, Path.GetDirectoryName(path));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task Search_NonSuccess_ThrowsProviderException()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"message\":\"bad key\"}"),
        });
        await Assert.ThrowsAsync<SubtitleProviderException>(() => client.SearchAsync("demo", "en"));
    }

    private OpenSubtitlesClient CreateClient(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) =>
        new(new HttpClient(new StubHandler(responseFactory)), "test-key");

    private static HttpResponseMessage Json(string value) =>
        new(HttpStatusCode.OK) { Content = new StringContent(value, Encoding.UTF8, "application/json") };

    private static byte[] BuildZip(params (string Name, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name);
                using var writer = new StreamWriter(entry.Open());
                writer.Write(content);
            }
        }

        return stream.ToArray();
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, true);
        }
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(responseFactory(request));
    }
}
