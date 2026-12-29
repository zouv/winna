using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using System.Net.Http;
using Winna.Core.Activation;
using Winna.Core.Playback;
using Winna.Core.Settings;
using Winna.Core.Subtitles;
using Winna.Playback;

namespace Winna.App.ViewModels;

public sealed class MainViewModel : ObservableObject, IAsyncDisposable
{
    private readonly IPlayerEngine? player;
    private readonly DispatcherQueue dispatcher;
    private readonly AppSettingsStore settingsStore;
    private readonly HistoryStore historyStore;
    private readonly HttpClient? subtitleHttpClient;
    private readonly OpenSubtitlesClient? subtitleClient;
    private AppSettings settings;
    private string? currentSource;
    private string? pendingResumeSource;
    private PlayerState state = PlayerState.Empty;
    private string statusMessage = "Ready";
    private string? errorMessage;
    private string? rendererError;
    private double position;
    private double volume = 100;
    private double volumeBeforeMute = 100;
    private double playbackSpeed = 1;
    private bool updatingPosition;
    private bool updatingTrackSelection;
    private int currentIndex = -1;
    private bool isPlaylistVisible;
    private bool autoHidePlaybackBar = true;
    private bool autoHideTitleBar = true;
    private bool subtitlesVisible = true;
    private bool isIncognito;
    private MediaTrack? selectedAudioTrack;
    private MediaTrack? selectedSubtitleTrack;
    private AudioFilterPreset selectedAudioFilter = AudioFilterPreset.All[0];
    private double audioDelay;
    private double subtitleDelay;
    private int subtitleFontSize = 55;
    private int subtitlePosition = 90;

    public MainViewModel(DispatcherQueue dispatcher)
    {
        this.dispatcher = dispatcher;
        var dataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Winna");
        settingsStore = new AppSettingsStore(Path.Combine(dataDirectory, "settings.json"));
        historyStore = new HistoryStore(Path.Combine(dataDirectory, "history.json"));
        settings = settingsStore.Load();
        volume = settings.Volume;
        playbackSpeed = settings.PlaybackSpeed;
        isPlaylistVisible = settings.PlaylistVisible;
        autoHidePlaybackBar = settings.AutoHidePlaybackBar;
        autoHideTitleBar = settings.AutoHideTitleBar;
        subtitleFontSize = settings.SubtitleFontSize;
        subtitlePosition = settings.SubtitlePosition;
        foreach (var entry in historyStore.Entries)
        {
            History.Add(entry);
        }

        var apiKey = Environment.GetEnvironmentVariable("WINNA_OPENSUBTITLES_API_KEY");
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            subtitleHttpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            subtitleClient = new OpenSubtitlesClient(subtitleHttpClient, apiKey);
        }

        try
        {
            player = new MpvPlayer();
            player.StateChanged += OnPlayerStateChanged;
            player.SetVolumeAsync(volume);
            player.SetPlaybackSpeedAsync(playbackSpeed);
            player.SetSubtitleStyleAsync(subtitleFontSize, subtitlePosition);
            statusMessage = "Playback engine ready";
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
            statusMessage = "Playback engine unavailable";
        }

        TogglePauseCommand = new AsyncRelayCommand(() => RunSafeAsync(TogglePauseAsync), () => player is not null);
        StopCommand = new AsyncRelayCommand(() => RunSafeAsync(StopAsync), () => player is not null);
        NextCommand = new AsyncRelayCommand(() => RunSafeAsync(() => MoveAsync(1)), () => Playlist.Count > 1);
        PreviousCommand = new AsyncRelayCommand(() => RunSafeAsync(() => MoveAsync(-1)), () => Playlist.Count > 1);
        ScreenshotCommand = new AsyncRelayCommand(() => RunSafeAsync(CaptureScreenshotAsync), () => player is not null);
    }

    public ObservableCollection<MediaItem> Playlist { get; } = new();

    public ObservableCollection<HistoryEntry> History { get; } = new();

    public ObservableCollection<MediaTrack> AudioTracks { get; } = new();

    public ObservableCollection<MediaTrack> SubtitleTracks { get; } = new();

    public ObservableCollection<PlaybackChapter> Chapters { get; } = new();

    internal event EventHandler<PlayerState>? PlaybackStateApplied;

    internal PlaybackStatus PlaybackStatus => state.Status;

    internal bool HasMultiplePlaylistItems => Playlist.Count > 1;

    public IReadOnlyList<AudioFilterPreset> AudioFilters => AudioFilterPreset.All;

    public AudioFilterPreset SelectedAudioFilter
    {
        get => selectedAudioFilter;
        set
        {
            if (value is null || !SetProperty(ref selectedAudioFilter, value) || player is null)
            {
                return;
            }

            _ = RunSafeAsync(() => player.SetAudioFilterAsync(value.Filter));
        }
    }

    public ICommand TogglePauseCommand { get; }

    public ICommand StopCommand { get; }

    public ICommand NextCommand { get; }

    public ICommand PreviousCommand { get; }

    public ICommand ScreenshotCommand { get; }

    private static readonly string InstanceLabel = string.Equals(
        Environment.GetEnvironmentVariable("WINNA_INSTANCE_SUFFIX"),
        "dev",
        StringComparison.OrdinalIgnoreCase) ? " [Dev]" : string.Empty;

    public string ProductName => "Winna" + InstanceLabel;

    public string WindowTitle => ProductName;

    public string MediaTitle => string.IsNullOrEmpty(state.MediaTitle) ? "Open something worth watching" : state.MediaTitle;

    /// <summary>标题栏正中显示的媒体文件名；无媒体时为空。</summary>
    public string TitleBarTitle => state.HasMedia ? state.MediaTitle : string.Empty;

    public string PlayPauseLabel => state.Status == PlaybackStatus.Playing ? "Pause" : "Play";

    // Segoe MDL2 / Fluent 图标：播放 E768、暂停 E769、音量 E767、静音 E74F。
    public string PlayPauseGlyph => state.Status == PlaybackStatus.Playing ? Glyph(0xE769) : Glyph(0xE768);

    public string VolumeGlyph => volume <= 0.5 ? Glyph(0xE74F) : Glyph(0xE767);

    private static string Glyph(int codePoint) => ((char)codePoint).ToString();

    public Visibility MediaVisibility => state.HasMedia ? Visibility.Visible : Visibility.Collapsed;

    public Visibility LoadingVisibility =>
        state.Status == PlaybackStatus.Loading ? Visibility.Visible : Visibility.Collapsed;

    public Visibility RecentVisibility => History.Count > 0 && !isIncognito ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>会话级无痕模式：不记录播放历史 / 断点，也不从历史恢复进度。</summary>
    public bool IsIncognito
    {
        get => isIncognito;
        set
        {
            if (SetProperty(ref isIncognito, value))
            {
                OnPropertyChanged(nameof(RecentVisibility));
                OnPropertyChanged(nameof(IncognitoVisibility));
            }
        }
    }

    public Visibility IncognitoVisibility => isIncognito ? Visibility.Visible : Visibility.Collapsed;

    private static string VersionNumber
    {
        get
        {
            var version = typeof(MainViewModel).Assembly.GetName().Version;
            return version is null ? string.Empty : $"{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    public string VersionText => $"Version {VersionNumber}";

    public string AppVersionText => $"v{VersionNumber}";

    public string PositionText => TimeDisplay.Format(state.PositionSeconds);

    public string DurationText => TimeDisplay.Format(state.DurationSeconds);

    public string SpeedText => PlaybackSpeed.ToString("0.00", CultureInfo.InvariantCulture) + "×";

    public string AudioDelayText => FormatDelay(audioDelay);

    public string SubtitleDelayText => FormatDelay(subtitleDelay);

    public string ResolutionText => MediaDetailsFormatter.Resolution(state.VideoWidth, state.VideoHeight);

    public string VideoCodecText => state.VideoCodec ?? "—";

    public string AudioCodecText => state.AudioCodec ?? "—";

    public string FrameRateText => MediaDetailsFormatter.FrameRate(state.FrameRate);

    public string FileSizeText => MediaDetailsFormatter.FileSize(state.FileSizeBytes);

    public int SubtitleFontSize
    {
        get => subtitleFontSize;
        set
        {
            if (!SetProperty(ref subtitleFontSize, Math.Clamp(value, 20, 120)) || player is null)
            {
                return;
            }

            _ = RunSafeAsync(() => player.SetSubtitleStyleAsync(subtitleFontSize, subtitlePosition));
        }
    }

    public int SubtitlePosition
    {
        get => subtitlePosition;
        set
        {
            if (!SetProperty(ref subtitlePosition, Math.Clamp(value, 0, 150)) || player is null)
            {
                return;
            }

            _ = RunSafeAsync(() => player.SetSubtitleStyleAsync(subtitleFontSize, subtitlePosition));
        }
    }

    public Visibility PlaceholderVisibility => state.HasMedia ? Visibility.Collapsed : Visibility.Visible;

    public Visibility PlaylistVisibility => IsPlaylistVisible ? Visibility.Visible : Visibility.Collapsed;

    public bool IsPlaylistVisible
    {
        get => isPlaylistVisible;
        set
        {
            if (SetProperty(ref isPlaylistVisible, value))
            {
                OnPropertyChanged(nameof(PlaylistVisibility));
            }
        }
    }

    public bool AutoHidePlaybackBar
    {
        get => autoHidePlaybackBar;
        set => SetProperty(ref autoHidePlaybackBar, value);
    }

    public bool AutoHideTitleBar
    {
        get => autoHideTitleBar;
        set => SetProperty(ref autoHideTitleBar, value);
    }

    public bool AutoLoadSiblingVideos
    {
        get => settings.AutoLoadSiblingVideos;
        set
        {
            if (settings.AutoLoadSiblingVideos == value)
            {
                return;
            }

            settings = settings with { AutoLoadSiblingVideos = value };
            OnPropertyChanged();
        }
    }

    public bool AutoPlayNext
    {
        get => settings.AutoPlayNext;
        set
        {
            if (settings.AutoPlayNext == value)
            {
                return;
            }

            settings = settings with { AutoPlayNext = value };
            OnPropertyChanged();
        }
    }

    public bool SubtitlesVisible
    {
        get => subtitlesVisible;
        set
        {
            if (!SetProperty(ref subtitlesVisible, value) || player is null)
            {
                return;
            }

            _ = RunSafeAsync(() => player.SetSubtitleVisibilityAsync(value));
        }
    }

    public bool ResumePlayback
    {
        get => settings.ResumePlayback;
        set
        {
            if (settings.ResumePlayback == value)
            {
                return;
            }

            settings = settings with { ResumePlayback = value };
            OnPropertyChanged();
        }
    }

    public string DataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Winna");

    public bool OnlineSubtitlesAvailable => subtitleClient is not null;

    public async Task<IReadOnlyList<OnlineSubtitle>> SearchOnlineSubtitlesAsync(
        string query,
        string language,
        CancellationToken cancellationToken = default)
    {
        if (subtitleClient is null)
        {
            throw new InvalidOperationException(
                "Online subtitles are disabled. Set WINNA_OPENSUBTITLES_API_KEY and restart Winna.");
        }

        var results = await subtitleClient.SearchAsync(query, language, cancellationToken);
        return results.Take(30).ToArray();
    }

    public async Task DownloadOnlineSubtitleAsync(
        OnlineSubtitle subtitle,
        CancellationToken cancellationToken = default)
    {
        if (subtitleClient is null)
        {
            throw new InvalidOperationException(
                "Online subtitles are disabled. Set WINNA_OPENSUBTITLES_API_KEY and restart Winna.");
        }

        var directory = Path.Combine(DataDirectory, "subtitles");
        var path = await subtitleClient.DownloadAsync(subtitle, directory, cancellationToken);
        await LoadSubtitleAsync(path);
    }

    public MediaTrack? SelectedAudioTrack
    {
        get => selectedAudioTrack;
        set
        {
            if (!SetProperty(ref selectedAudioTrack, value) || updatingTrackSelection || value is null || player is null)
            {
                return;
            }

            _ = RunSafeAsync(async () =>
            {
                await player.SelectTrackAsync(MediaTrackKind.Audio, value.Id);
                await RefreshTracksAsync();
            });
        }
    }

    public MediaTrack? SelectedSubtitleTrack
    {
        get => selectedSubtitleTrack;
        set
        {
            if (!SetProperty(ref selectedSubtitleTrack, value) || updatingTrackSelection || value is null || player is null)
            {
                return;
            }

            _ = RunSafeAsync(async () =>
            {
                await player.SelectTrackAsync(MediaTrackKind.Subtitle, value.Id);
                await RefreshTracksAsync();
            });
        }
    }

    public double Position
    {
        get => position;
        set
        {
            if (!SetProperty(ref position, value) || updatingPosition || player is null || state.DurationSeconds <= 0)
            {
                return;
            }

            var seconds = value / 1000 * state.DurationSeconds;
            _ = RunSafeAsync(() => player.SeekAsync(seconds));
        }
    }

    public double Volume
    {
        get => volume;
        set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (!SetProperty(ref volume, clamped))
            {
                return;
            }

            OnPropertyChanged(nameof(VolumeGlyph));
            if (player is null)
            {
                return;
            }

            _ = RunSafeAsync(() => player.SetVolumeAsync(clamped));
        }
    }

    /// <summary>IINA 的静音按钮行为：记住上一次音量，再次点击恢复。</summary>
    public void ToggleMute()
    {
        if (volume > 0)
        {
            volumeBeforeMute = volume;
            Volume = 0;
        }
        else
        {
            Volume = volumeBeforeMute > 0 ? volumeBeforeMute : 100;
        }
    }

    public double PlaybackSpeed
    {
        get => playbackSpeed;
        set
        {
            var boundedValue = Math.Clamp(value, 0.25, 4);
            if (!SetProperty(ref playbackSpeed, boundedValue))
            {
                return;
            }

            OnPropertyChanged(nameof(SpeedText));
            if (player is not null)
            {
                _ = RunSafeAsync(() => player.SetPlaybackSpeedAsync(boundedValue));
            }
        }
    }

    public string StatusMessage
    {
        get => statusMessage;
        private set => SetProperty(ref statusMessage, value);
    }

    public string? ErrorMessage
    {
        get => errorMessage;
        private set
        {
            if (SetProperty(ref errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    internal MpvPlayer? NativePlayer => player as MpvPlayer;

    internal void ReportError(string message)
    {
        rendererError = message;
        ErrorMessage = message;
        StatusMessage = "Video renderer unavailable";
    }

    internal void ClearRendererError()
    {
        rendererError = null;
        ErrorMessage = null;
    }

    public async Task OpenFilesAsync(IEnumerable<string> paths)
    {
        SavePlaybackCheckpoint();
        var resolved = paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => MediaSourceResolver.Resolve(path))
            .ToArray();
        if (resolved.Length == 0)
        {
            return;
        }

        // 打开单个本地视频时，自动识别同目录视频（自然排序）作为播放列表。
        var sources = resolved;
        var initialIndex = 0;
        if (AutoLoadSiblingVideos
            && resolved.Length == 1
            && MediaDirectoryScanner.TryResolveLocalPath(resolved[0], out var localPath)
            && MediaDirectoryScanner.TryDiscover(localPath) is { } discovered)
        {
            sources = discovered.Sources.ToArray();
            initialIndex = discovered.CurrentIndex;
        }

        var items = sources.Select(source => new MediaItem(source)).ToArray();
        Playlist.Clear();
        AudioTracks.Clear();
        SubtitleTracks.Clear();
        Chapters.Clear();
        foreach (var item in items)
        {
            Playlist.Add(item);
        }

        currentIndex = Math.Clamp(initialIndex, 0, items.Length - 1);
        NotifyPlaylistCommands();
        await RunSafeAsync(OpenCurrentAsync);
    }

    public async Task OpenPlaylistItemAsync(MediaItem item)
    {
        var index = Playlist.IndexOf(item);
        if (index < 0)
        {
            return;
        }

        currentIndex = index;
        SavePlaybackCheckpoint();
        await RunSafeAsync(OpenCurrentAsync);
    }

    public Task OpenHistoryItemAsync(HistoryEntry entry) => OpenFilesAsync(new[] { entry.Source });

    public Task OpenChapterAsync(PlaybackChapter chapter) =>
        RunSafeAsync(() => player!.SeekAsync(chapter.StartSeconds));

    public Task SeekByAsync(double seconds) => RunSafeAsync(() => player!.SeekByAsync(seconds));

    public Task SeekToAsync(double seconds) => RunSafeAsync(() => player!.SeekAsync(seconds));

    public Task AdjustAudioDelayAsync(double delta) => AdjustDelayAsync(isSubtitle: false, delta);

    public Task AdjustSubtitleDelayAsync(double delta) => AdjustDelayAsync(isSubtitle: true, delta);

    private async Task AdjustDelayAsync(bool isSubtitle, double delta)
    {
        if (player is null)
        {
            return;
        }

        var current = isSubtitle ? subtitleDelay : audioDelay;
        var target = Math.Clamp(current + delta, -30, 30);
        try
        {
            if (isSubtitle)
            {
                await player.SetSubtitleDelayAsync(target);
                subtitleDelay = target;
                OnPropertyChanged(nameof(SubtitleDelayText));
            }
            else
            {
                await player.SetAudioDelayAsync(target);
                audioDelay = target;
                OnPropertyChanged(nameof(AudioDelayText));
            }
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
            StatusMessage = "Playback error";
        }
    }

    public async Task EnqueueFilesAsync(IEnumerable<string> paths)
    {
        var items = paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => new MediaItem(MediaSourceResolver.Resolve(path)))
            .ToArray();
        if (items.Length == 0)
        {
            return;
        }

        foreach (var item in items)
        {
            Playlist.Add(item);
        }

        NotifyPlaylistCommands();
        if (currentIndex < 0)
        {
            currentIndex = 0;
            await RunSafeAsync(OpenCurrentAsync);
        }
    }

    public async Task RemovePlaylistItemsAsync(IEnumerable<MediaItem> items)
    {
        var removed = items.ToHashSet();
        if (removed.Count == 0)
        {
            return;
        }

        SavePlaybackCheckpoint();
        var currentSourceBeforeRemoval = currentSource;
        foreach (var item in removed.ToArray())
        {
            Playlist.Remove(item);
        }

        NotifyPlaylistCommands();
        if (Playlist.Count == 0)
        {
            currentIndex = -1;
            currentSource = null;
            await RunSafeAsync(StopAsync);
            return;
        }

        if (currentSourceBeforeRemoval is null || !Playlist.Any(item => item.Source == currentSourceBeforeRemoval))
        {
            currentIndex = Math.Clamp(currentIndex, 0, Playlist.Count - 1);
            await RunSafeAsync(OpenCurrentAsync);
        }
    }

    private static string FormatDelay(double seconds) =>
        (seconds >= 0 ? "+" : string.Empty) + seconds.ToString("0.0", CultureInfo.InvariantCulture) + "s";

    public Task LoadSubtitleAsync(string path) => RunSafeAsync(async () =>
    {
        await player!.LoadSubtitleAsync(path);
        await player.SetSubtitleVisibilityAsync(true);
        SubtitlesVisible = true;
        await RefreshTracksAsync();
    });

    public async ValueTask DisposeAsync()
    {
        SavePlaybackCheckpoint();
        settings = settings with
        {
            Volume = Volume,
            PlaybackSpeed = PlaybackSpeed,
            PlaylistVisible = IsPlaylistVisible,
            AutoHidePlaybackBar = AutoHidePlaybackBar,
            AutoHideTitleBar = AutoHideTitleBar,
            SubtitleFontSize = SubtitleFontSize,
            SubtitlePosition = SubtitlePosition,
        };
        try
        {
            settingsStore.Save(settings);
        }
        catch (Exception exception)
        {
            AppLog.Error("Settings.Save", exception);
        }

        if (player is not null)
        {
            player.StateChanged -= OnPlayerStateChanged;
            await player.DisposeAsync();
        }

        subtitleHttpClient?.Dispose();
    }

    private Task OpenCurrentAsync()
    {
        if (player is null || currentIndex < 0 || currentIndex >= Playlist.Count)
        {
            return Task.CompletedTask;
        }

        currentSource = Playlist[currentIndex].Source;
        pendingResumeSource = currentSource;
        return player.OpenAsync(currentSource);
    }

    private async Task TogglePauseAsync()
    {
        if (player is null)
        {
            return;
        }

        if (state.Status is PlaybackStatus.Empty or PlaybackStatus.Stopped or PlaybackStatus.Ended)
        {
            await OpenCurrentAsync();
        }
        else
        {
            await player.TogglePauseAsync();
        }
    }

    private Task StopAsync()
    {
        SavePlaybackCheckpoint();
        return player?.StopAsync() ?? Task.CompletedTask;
    }

    private Task AdvanceAfterEndedAsync()
    {
        if (currentIndex < 0 || currentIndex >= Playlist.Count - 1)
        {
            return Task.CompletedTask;
        }

        SavePlaybackCheckpoint();
        currentIndex++;
        return OpenCurrentAsync();
    }

    private Task MoveAsync(int offset)
    {
        if (Playlist.Count == 0)
        {
            return Task.CompletedTask;
        }

        SavePlaybackCheckpoint();

        currentIndex = (currentIndex + offset + Playlist.Count) % Playlist.Count;
        return OpenCurrentAsync();
    }

    private void SavePlaybackCheckpoint()
    {
        if (isIncognito || currentSource is null || state.DurationSeconds <= 0)
        {
            return;
        }

        try
        {
            historyStore.Record(currentSource, state.PositionSeconds, state.DurationSeconds);
            History.Clear();
            foreach (var entry in historyStore.Entries)
            {
                History.Add(entry);
            }

            OnPropertyChanged(nameof(RecentVisibility));
        }
        catch (Exception exception)
        {
            AppLog.Error("History.Save", exception);
        }
    }

    private async Task CaptureScreenshotAsync()
    {
        if (player is null)
        {
            return;
        }

        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (string.IsNullOrEmpty(pictures))
        {
            pictures = Path.GetFullPath("Screenshots");
        }

        var fileName = $"Winna_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png";
        var path = Path.Combine(pictures, "Winna", fileName);
        await player.CaptureScreenshotAsync(path);
        StatusMessage = $"Screenshot saved: {fileName}";
    }

    private async Task RefreshTracksAsync()
    {
        if (player is null)
        {
            return;
        }

        var tracks = await player.GetTracksAsync();
        AudioTracks.Clear();
        SubtitleTracks.Clear();
        foreach (var track in tracks)
        {
            if (track.Kind == MediaTrackKind.Audio)
            {
                AudioTracks.Add(track);
            }
            else if (track.Kind == MediaTrackKind.Subtitle)
            {
                SubtitleTracks.Add(track);
            }
        }

        updatingTrackSelection = true;
        SelectedAudioTrack = AudioTracks.FirstOrDefault(track => track.IsSelected);
        SelectedSubtitleTrack = SubtitleTracks.FirstOrDefault(track => track.IsSelected);
        updatingTrackSelection = false;
    }

    private async Task RefreshChaptersAsync()
    {
        if (player is null)
        {
            return;
        }

        var chapters = await player.GetChaptersAsync();
        Chapters.Clear();
        foreach (var chapter in chapters)
        {
            Chapters.Add(chapter);
        }
    }

    private async Task RunSafeAsync(Func<Task> action)
    {
        if (player is null)
        {
            StatusMessage = "Playback engine unavailable";
            return;
        }

        try
        {
            ErrorMessage = rendererError;
            await action();
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
            StatusMessage = "Playback error";
        }
    }

    private void OnPlayerStateChanged(object? sender, PlayerState value)
    {
        dispatcher.TryEnqueue(() => ApplyState(value));
    }

    private void ApplyState(PlayerState value)
    {
        var previous = state;
        var refreshTracks = value.MediaTitle != previous.MediaTitle
            || value.TrackCount != previous.TrackCount
            || (previous.DurationSeconds <= 0 && value.DurationSeconds > 0);
        var refreshChapters = value.MediaTitle != previous.MediaTitle
            || value.ChapterCount != previous.ChapterCount;
        state = value;
        if (pendingResumeSource is not null
            && currentSource == pendingResumeSource
            && value.DurationSeconds > 0)
        {
            pendingResumeSource = null;
            var history = settings.ResumePlayback && !isIncognito ? historyStore.Find(currentSource) : null;
            if (history is not null && history.PositionSeconds >= 5
                && history.PositionSeconds < value.DurationSeconds - 5)
            {
                _ = RunSafeAsync(() => player!.SeekAsync(history.PositionSeconds));
            }
        }

        StatusMessage = value.Status switch
        {
            PlaybackStatus.Empty => "Ready",
            PlaybackStatus.Loading => "Loading media",
            PlaybackStatus.Playing => "Playing",
            PlaybackStatus.Paused => "Paused",
            PlaybackStatus.Stopped => "Stopped",
            PlaybackStatus.Ended => "Finished",
            PlaybackStatus.Error => "Playback error",
            _ => StatusMessage,
        };
        if (value.ErrorMessage is not null)
        {
            ErrorMessage = value.ErrorMessage;
        }

        updatingPosition = true;
        Position = value.DurationSeconds > 0 ? value.PositionSeconds / value.DurationSeconds * 1000 : 0;
        updatingPosition = false;
        Volume = value.Volume;
        PlaybackSpeed = value.PlaybackSpeed;
        audioDelay = value.AudioDelaySeconds;
        subtitleDelay = value.SubtitleDelaySeconds;
        OnPropertyChanged(nameof(AudioDelayText));
        OnPropertyChanged(nameof(SubtitleDelayText));
        OnPropertyChanged(nameof(ResolutionText));
        OnPropertyChanged(nameof(VideoCodecText));
        OnPropertyChanged(nameof(AudioCodecText));
        OnPropertyChanged(nameof(FrameRateText));
        OnPropertyChanged(nameof(FileSizeText));
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(MediaTitle));
        OnPropertyChanged(nameof(TitleBarTitle));
        OnPropertyChanged(nameof(PlayPauseLabel));
        OnPropertyChanged(nameof(PlayPauseGlyph));
        OnPropertyChanged(nameof(PlaceholderVisibility));
        OnPropertyChanged(nameof(PositionText));
        OnPropertyChanged(nameof(DurationText));
        if (previous.HasMedia != value.HasMedia)
        {
            OnPropertyChanged(nameof(MediaVisibility));
        }

        if (previous.Status != value.Status)
        {
            OnPropertyChanged(nameof(LoadingVisibility));
        }
        if (refreshTracks)
        {
            _ = RunSafeAsync(RefreshTracksAsync);
        }

        if (refreshChapters)
        {
            _ = RunSafeAsync(RefreshChaptersAsync);
        }

        PlaybackStateApplied?.Invoke(this, value);

        // 播完自动切到播放列表下一项（不是循环）；放在状态应用末尾，避免提前改写 currentSource。
        if (previous.Status != PlaybackStatus.Ended
            && value.Status == PlaybackStatus.Ended
            && settings.AutoPlayNext
            && currentIndex >= 0
            && currentIndex < Playlist.Count - 1)
        {
            _ = RunSafeAsync(AdvanceAfterEndedAsync);
        }
    }

    private void NotifyPlaylistCommands()
    {
        (NextCommand as AsyncRelayCommand)?.NotifyCanExecuteChanged();
        (PreviousCommand as AsyncRelayCommand)?.NotifyCanExecuteChanged();
    }
}
