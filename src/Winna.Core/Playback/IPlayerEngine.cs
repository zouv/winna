namespace Winna.Core.Playback;

public interface IPlayerEngine : IAsyncDisposable
{
    event EventHandler<PlayerState>? StateChanged;

    PlayerState State { get; }

    Task OpenAsync(string source, CancellationToken cancellationToken = default);

    Task TogglePauseAsync(CancellationToken cancellationToken = default);

    Task StopAsync(CancellationToken cancellationToken = default);

    Task SeekAsync(double positionSeconds, CancellationToken cancellationToken = default);

    Task SeekByAsync(double offsetSeconds, CancellationToken cancellationToken = default);

    Task SetPlaybackSpeedAsync(double speed, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MediaTrack>> GetTracksAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PlaybackChapter>> GetChaptersAsync(CancellationToken cancellationToken = default);

    Task SelectTrackAsync(MediaTrackKind kind, long id, CancellationToken cancellationToken = default);

    Task LoadSubtitleAsync(string path, CancellationToken cancellationToken = default);

    Task SetSubtitleVisibilityAsync(bool visible, CancellationToken cancellationToken = default);

    Task SetAudioFilterAsync(string filter, CancellationToken cancellationToken = default);

    Task SetAudioDelayAsync(double seconds, CancellationToken cancellationToken = default);

    Task SetSubtitleDelayAsync(double seconds, CancellationToken cancellationToken = default);

    Task SetSubtitleStyleAsync(int fontSize, int position, CancellationToken cancellationToken = default);

    Task CaptureScreenshotAsync(string path, CancellationToken cancellationToken = default);

    Task SetVolumeAsync(double volume, CancellationToken cancellationToken = default);
}
