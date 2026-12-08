using System.IO.Compression;
using System.Net.Http.Json;
using System.Text.Json;

namespace Winna.Core.Subtitles;

public sealed class OpenSubtitlesClient : ISubtitleProvider
{
    private const int MaxDownloadBytes = 25 * 1024 * 1024;
    private const int MaxSubtitleBytes = 10 * 1024 * 1024;
    private static readonly string[] SubtitleExtensions = [".srt", ".ass", ".ssa", ".vtt", ".sub"];
    private readonly HttpClient httpClient;
    private readonly string apiKey;

    public OpenSubtitlesClient(HttpClient httpClient, string apiKey)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        this.httpClient = httpClient;
        this.apiKey = apiKey;
    }

    public string Name => "OpenSubtitles";

    public async Task<IReadOnlyList<OnlineSubtitle>> SearchAsync(
        string query,
        string? language,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        var languageFilter = string.IsNullOrWhiteSpace(language) ? "en" : language;
        var requestUri =
            $"https://api.opensubtitles.com/api/v1/subtitles?query={Uri.EscapeDataString(query)}&languages={Uri.EscapeDataString(languageFilter)}";
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        AddHeaders(request);
        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var results = new List<OnlineSubtitle>();
        foreach (var item in data.EnumerateArray())
        {
            if (!item.TryGetProperty("attributes", out var attributes)
                || !attributes.TryGetProperty("files", out var files)
                || files.ValueKind != JsonValueKind.Array
                || files.GetArrayLength() == 0
                || !files[0].TryGetProperty("file_id", out var fileId)
                || !fileId.TryGetInt64(out var id))
            {
                continue;
            }

            var title = GetString(attributes, "feature_details", "title")
                ?? GetString(attributes, "movie_name")
                ?? GetString(attributes, "release")
                ?? "Untitled";
            var release = GetString(attributes, "release");
            var languageCode = GetString(attributes, "language") ?? languageFilter;
            var downloads = attributes.TryGetProperty("download_count", out var downloadElement)
                && downloadElement.TryGetInt32(out var count) ? count : 0;
            results.Add(new OnlineSubtitle(Name, id.ToString(System.Globalization.CultureInfo.InvariantCulture), title, languageCode, release, downloads));
        }

        return results;
    }

    public async Task<string> DownloadAsync(
        OnlineSubtitle subtitle,
        string destinationDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subtitle);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);
        if (!long.TryParse(subtitle.Id, out var fileId))
        {
            throw new SubtitleProviderException("The subtitle file id is invalid.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.opensubtitles.com/api/v1/download")
        {
            Content = JsonContent.Create(new { file_id = fileId }),
        };
        AddHeaders(request);
        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        if (!document.RootElement.TryGetProperty("link", out var linkElement)
            || linkElement.GetString() is not { Length: > 0 } link)
        {
            throw new SubtitleProviderException("OpenSubtitles did not return a download link.");
        }

        using var downloadResponse = await httpClient.GetAsync(link, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(downloadResponse, cancellationToken).ConfigureAwait(false);
        var bytes = await ReadLimitedAsync(downloadResponse, MaxDownloadBytes, cancellationToken).ConfigureAwait(false);
        Directory.CreateDirectory(destinationDirectory);
        var baseName = $"Winna_{Sanitize(subtitle.Provider)}_{subtitle.Id}";
        if (IsZip(bytes))
        {
            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            foreach (var entry in archive.Entries)
            {
                var extension = Path.GetExtension(entry.FullName);
                if (entry.FullName.EndsWith('/') || !SubtitleExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (entry.Length > MaxSubtitleBytes)
                {
                    continue;
                }

                var outputPath = Path.Combine(destinationDirectory, baseName + extension.ToLowerInvariant());
                await using var input = entry.Open();
                await using var output = File.Create(outputPath);
                await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                return outputPath;
            }

            throw new SubtitleProviderException("The downloaded archive did not contain a supported subtitle file.");
        }

        var fallbackPath = Path.Combine(destinationDirectory, baseName + ".srt");
        await File.WriteAllBytesAsync(fallbackPath, bytes, cancellationToken).ConfigureAwait(false);
        return fallbackPath;
    }

    private void AddHeaders(HttpRequestMessage request)
    {
        request.Headers.TryAddWithoutValidation("Api-Key", apiKey);
        request.Headers.TryAddWithoutValidation("User-Agent", "Winna/0.1.1");
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        throw new SubtitleProviderException(
            $"OpenSubtitles returned {(int)response.StatusCode}: {Truncate(body, 300)}");
    }

    private static async Task<byte[]> ReadLimitedAsync(
        HttpResponseMessage response,
        int limit,
        CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > limit)
        {
            throw new SubtitleProviderException("The subtitle download is too large.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            if (memory.Length + read > limit)
            {
                throw new SubtitleProviderException("The subtitle download is too large.");
            }

            memory.Write(buffer, 0, read);
        }

        return memory.ToArray();
    }

    private static string? GetString(JsonElement element, params string[] path)
    {
        var current = element;
        foreach (var segment in path)
        {
            if (!current.TryGetProperty(segment, out current))
            {
                return null;
            }
        }

        return current.ValueKind == JsonValueKind.String ? current.GetString() : null;
    }

    private static bool IsZip(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 4 && bytes[0] == (byte)'P' && bytes[1] == (byte)'K';

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(value.Select(character => invalid.Contains(character) ? '_' : character).ToArray());
    }

    private static string Truncate(string value, int length) =>
        value.Length <= length ? value : value[..length];
}
