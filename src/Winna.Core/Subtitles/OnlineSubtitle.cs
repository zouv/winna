namespace Winna.Core.Subtitles;

public sealed record OnlineSubtitle(
    string Provider,
    string Id,
    string Title,
    string Language,
    string? Release,
    int DownloadCount)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Release)
        ? $"{Title} [{Language}]"
        : $"{Title} · {Release} [{Language}]";
}

public interface ISubtitleProvider
{
    string Name { get; }

    Task<IReadOnlyList<OnlineSubtitle>> SearchAsync(
        string query,
        string? language,
        CancellationToken cancellationToken = default);

    Task<string> DownloadAsync(
        OnlineSubtitle subtitle,
        string destinationDirectory,
        CancellationToken cancellationToken = default);
}

public sealed class SubtitleProviderException : Exception
{
    public SubtitleProviderException(string message)
        : base(message)
    {
    }

    public SubtitleProviderException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
