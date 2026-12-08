using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Winna.Core.Playback;
using Winna.Playback.Native;

namespace Winna.Playback;

public sealed class MpvPlayer : IPlayerEngine
{
    private readonly object syncRoot = new();
    private readonly object renderSync = new();
    private readonly CancellationTokenSource disposalSource = new();
    private readonly Task pollingTask;
    private IntPtr handle;
    private IntPtr renderContext;
    private GCHandle renderCallbackHandle;
    private PlayerState state = PlayerState.Empty;
    private bool disposed;

    public MpvPlayer()
    {
        lock (syncRoot)
        {
            try
            {
                handle = LibMpv.Create();
                if (handle == IntPtr.Zero)
                {
                    throw new MpvException("libmpv could not create a player instance.", -1);
                }

                SetOption("vo", "libmpv");
                SetOption("hwdec", "auto-safe");
                SetOption("force-window", "no");
                SetOption("input-default-bindings", "no");
                SetOption("osc", "no");
                SetOption("terminal", "no");
                SetOption("idle", "yes");
                SetOption("keep-open", "yes");
                SetOption("sub-auto", "fuzzy");
                LibMpv.Check(LibMpv.Initialize(handle));
            }
            catch (DllNotFoundException exception)
            {
                throw new MpvException(
                    "libmpv was not found. Run 'sh manager.sh setup' or set WINNA_LIBMPV_DIR.",
                    exception);
            }
            catch
            {
                if (handle != IntPtr.Zero)
                {
                    LibMpv.TerminateDestroy(handle);
                    handle = IntPtr.Zero;
                }

                throw;
            }
        }

        pollingTask = PollPropertiesAsync(disposalSource.Token);
    }

    public event EventHandler<PlayerState>? StateChanged;

    public event EventHandler? VideoFrameRequested;

    public PlayerState State => state;

    public Task OpenAsync(string source, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            LibMpv.Command(handle, "loadfile", source, "replace");
            UpdateState(state with
            {
                Status = PlaybackStatus.Loading,
                MediaTitle = GetTitleFromSource(source),
                PositionSeconds = 0,
                DurationSeconds = 0,
                ErrorMessage = null,
            });
        }

        return Task.CompletedTask;
    }

    public Task TogglePauseAsync(CancellationToken cancellationToken = default)
    {
        return ExecuteAsync("cycle", "pause", cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            LibMpv.Command(handle, "stop");
            UpdateState(PlayerState.Empty with { Volume = state.Volume, Status = PlaybackStatus.Stopped });
        }

        return Task.CompletedTask;
    }

    public Task SeekAsync(double positionSeconds, CancellationToken cancellationToken = default)
    {
        if (!double.IsFinite(positionSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(positionSeconds));
        }

        return SetPropertyAsync("time-pos", Math.Max(0, positionSeconds), cancellationToken);
    }

    public Task SeekByAsync(double offsetSeconds, CancellationToken cancellationToken = default)
    {
        if (!double.IsFinite(offsetSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(offsetSeconds));
        }

        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            LibMpv.Command(
                handle,
                "seek",
                offsetSeconds.ToString("R", CultureInfo.InvariantCulture),
                "relative");
        }

        return Task.CompletedTask;
    }

    public Task SetPlaybackSpeedAsync(double speed, CancellationToken cancellationToken = default)
    {
        if (!double.IsFinite(speed))
        {
            throw new ArgumentOutOfRangeException(nameof(speed));
        }

        var boundedSpeed = Math.Clamp(speed, 0.25, 4);
        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            SetProperty("speed", boundedSpeed);
            UpdateState(state with { PlaybackSpeed = boundedSpeed });
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<MediaTrack>> GetTracksAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            var count = GetInt("track-list/count") ?? 0;
            var tracks = new List<MediaTrack>(count);
            for (var index = 0; index < count; index++)
            {
                var prefix = $"track-list/{index}";
                var kind = GetString($"{prefix}/type") switch
                {
                    "video" => MediaTrackKind.Video,
                    "audio" => MediaTrackKind.Audio,
                    "sub" => MediaTrackKind.Subtitle,
                    _ => (MediaTrackKind?)null,
                };
                if (kind is null || GetLong($"{prefix}/id") is not { } id)
                {
                    continue;
                }

                tracks.Add(new MediaTrack(
                    id,
                    kind.Value,
                    GetString($"{prefix}/title"),
                    GetString($"{prefix}/lang"),
                    GetString($"{prefix}/selected") == "yes"));
            }

            return Task.FromResult<IReadOnlyList<MediaTrack>>(tracks);
        }
    }

    public Task<IReadOnlyList<PlaybackChapter>> GetChaptersAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            var count = GetInt("chapter-list/count") ?? 0;
            var chapters = new List<PlaybackChapter>(count);
            for (var index = 0; index < count; index++)
            {
                var prefix = $"chapter-list/{index}";
                var start = GetDouble($"{prefix}/time");
                if (start is null)
                {
                    continue;
                }

                chapters.Add(new PlaybackChapter(
                    index,
                    GetString($"{prefix}/title") ?? $"Chapter {index + 1}",
                    start.Value));
            }

            return Task.FromResult<IReadOnlyList<PlaybackChapter>>(chapters);
        }
    }

    public Task SelectTrackAsync(MediaTrackKind kind, long id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var property = kind switch
        {
            MediaTrackKind.Video => "vid",
            MediaTrackKind.Audio => "aid",
            MediaTrackKind.Subtitle => "sid",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        lock (syncRoot)
        {
            ThrowIfDisposed();
            SetPropertyString(property, id.ToString(CultureInfo.InvariantCulture));
        }

        return Task.CompletedTask;
    }

    public Task LoadSubtitleAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            LibMpv.Command(handle, "sub-add", path, "select");
        }

        return Task.CompletedTask;
    }

    public Task SetSubtitleVisibilityAsync(bool visible, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            SetPropertyString("sub-visibility", visible ? "yes" : "no");
        }

        return Task.CompletedTask;
    }

    public Task SetAudioFilterAsync(string filter, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            if (string.IsNullOrEmpty(filter))
            {
                LibMpv.Command(handle, "af", "clr");
            }
            else
            {
                LibMpv.Command(handle, "af", "set", filter);
            }
        }

        return Task.CompletedTask;
    }

    public Task SetAudioDelayAsync(double seconds, CancellationToken cancellationToken = default)
        => SetDelayAsync("audio-delay", seconds, cancellationToken);

    public Task SetSubtitleDelayAsync(double seconds, CancellationToken cancellationToken = default)
        => SetDelayAsync("sub-delay", seconds, cancellationToken);

    public Task SetSubtitleStyleAsync(int fontSize, int position, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            SetProperty("sub-font-size", Math.Clamp(fontSize, 20, 120));
            SetProperty("sub-pos", Math.Clamp(position, 0, 150));
        }

        return Task.CompletedTask;
    }

    private Task SetDelayAsync(string property, double seconds, CancellationToken cancellationToken)
    {
        if (!double.IsFinite(seconds))
        {
            throw new ArgumentOutOfRangeException(nameof(seconds));
        }

        var bounded = Math.Clamp(seconds, -30, 30);
        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            SetProperty(property, bounded);
        }

        return Task.CompletedTask;
    }

    public Task CaptureScreenshotAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = Path.GetFullPath(path);
        if (Path.GetDirectoryName(fullPath) is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
        }

        lock (syncRoot)
        {
            ThrowIfDisposed();
            LibMpv.Command(handle, "screenshot-to-file", fullPath, "subtitles");
        }

        return Task.CompletedTask;
    }

    public Task SetVolumeAsync(double volume, CancellationToken cancellationToken = default)
    {
        if (!double.IsFinite(volume))
        {
            throw new ArgumentOutOfRangeException(nameof(volume));
        }

        var boundedVolume = Math.Clamp(volume, 0, 100);
        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            SetProperty("volume", boundedVolume);
            UpdateState(state with { Volume = boundedVolume });
        }

        return Task.CompletedTask;
    }

    public void SetHardwareDecodingEnabled(bool enabled)
    {
        lock (syncRoot)
        {
            ThrowIfDisposed();
            SetPropertyString("hwdec", enabled ? "auto-safe" : "no");
        }
    }

    public unsafe void AttachD3D11Device(IntPtr device)
    {
        if (device == IntPtr.Zero)
        {
            throw new ArgumentException("A valid ID3D11Device pointer is required.", nameof(device));
        }

        lock (renderSync)
        {
            ThrowIfDisposed();
            FreeRenderContext();
            var initParameters = new MpvD3D11InitParams { Device = device };
            var initHandle = GCHandle.Alloc(initParameters, GCHandleType.Pinned);
            var apiType = Marshal.StringToCoTaskMemUTF8("d3d11");
            try
            {
                var parameters = new[]
                {
                    new MpvRenderParam(MpvRenderParamType.ApiType, apiType),
                    new MpvRenderParam(MpvRenderParamType.D3D11InitParams, initHandle.AddrOfPinnedObject()),
                    default(MpvRenderParam),
                };
                fixed (MpvRenderParam* parameterPointer = parameters)
                {
                    LibMpv.Check(LibMpv.RenderContextCreate(out renderContext, handle, parameterPointer));
                }

                renderCallbackHandle = GCHandle.Alloc(this);
                LibMpv.RenderContextSetUpdateCallback(
                    renderContext,
                    (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, void>)&OnRenderUpdate,
                    GCHandle.ToIntPtr(renderCallbackHandle));
            }
            catch
            {
                FreeRenderContext();
                throw;
            }
            finally
            {
                initHandle.Free();
                Marshal.FreeCoTaskMem(apiType);
            }
        }
    }

    public unsafe void RenderD3D11Frame(IntPtr texture)
    {
        if (texture == IntPtr.Zero)
        {
            return;
        }

        lock (renderSync)
        {
            if (disposed || renderContext == IntPtr.Zero)
            {
                return;
            }

            var frameBuffer = new MpvD3D11Fbo { Texture = texture };
            var frameBufferHandle = GCHandle.Alloc(frameBuffer, GCHandleType.Pinned);
            try
            {
                var parameters = new[]
                {
                    new MpvRenderParam(MpvRenderParamType.D3D11Fbo, frameBufferHandle.AddrOfPinnedObject()),
                    default(MpvRenderParam),
                };
                fixed (MpvRenderParam* parameterPointer = parameters)
                {
                    LibMpv.Check(LibMpv.RenderContextRender(renderContext, parameterPointer));
                }
            }
            finally
            {
                frameBufferHandle.Free();
            }
        }
    }

    public void ReportD3D11FramePresented()
    {
        lock (renderSync)
        {
            if (!disposed && renderContext != IntPtr.Zero)
            {
                LibMpv.RenderContextReportSwap(renderContext);
            }
        }
    }

    public void DetachD3D11Device()
    {
        lock (renderSync)
        {
            FreeRenderContext();
        }
    }

    public async ValueTask DisposeAsync()
    {
        lock (syncRoot)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
        }

        await disposalSource.CancelAsync().ConfigureAwait(false);
        try
        {
            await pollingTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        DetachD3D11Device();
        lock (syncRoot)
        {
            if (handle != IntPtr.Zero)
            {
                LibMpv.TerminateDestroy(handle);
                handle = IntPtr.Zero;
            }
        }

        disposalSource.Dispose();
    }

    private Task ExecuteAsync(string command, string argument, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            LibMpv.Command(handle, command, argument);
        }

        return Task.CompletedTask;
    }

    private Task SetPropertyAsync(string name, double value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (syncRoot)
        {
            ThrowIfDisposed();
            SetProperty(name, value);
        }

        return Task.CompletedTask;
    }

    private async Task PollPropertiesAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            lock (syncRoot)
            {
                if (disposed)
                {
                    return;
                }

                try
                {
                    var current = state;
                    if (!current.HasMedia)
                    {
                        continue;
                    }

                    var idle = GetString("idle-active") == "yes";
                    if (idle)
                    {
                        UpdateState(current with
                        {
                            Status = PlaybackStatus.Error,
                            ErrorMessage = "The media could not be loaded or contains no playable stream.",
                        });
                        continue;
                    }

                    var pause = GetString("pause") == "yes";
                    var ended = GetString("eof-reached") == "yes";
                    var status = ended
                        ? PlaybackStatus.Ended
                        : pause ? PlaybackStatus.Paused : PlaybackStatus.Playing;
                    UpdateState(current with
                    {
                        Status = status,
                        MediaTitle = GetString("media-title") ?? current.MediaTitle,
                        PositionSeconds = GetDouble("time-pos") ?? current.PositionSeconds,
                        DurationSeconds = GetDouble("duration") ?? current.DurationSeconds,
                        Volume = GetDouble("volume") ?? current.Volume,
                        PlaybackSpeed = GetDouble("speed") ?? current.PlaybackSpeed,
                        TrackCount = GetInt("track-list/count") ?? current.TrackCount,
                        ChapterCount = GetInt("chapter-list/count") ?? current.ChapterCount,
                        AudioDelaySeconds = GetDouble("audio-delay") ?? current.AudioDelaySeconds,
                        SubtitleDelaySeconds = GetDouble("sub-delay") ?? current.SubtitleDelaySeconds,
                        VideoWidth = GetInt("width") ?? current.VideoWidth,
                        VideoHeight = GetInt("height") ?? current.VideoHeight,
                        VideoCodec = GetString("video-codec") ?? current.VideoCodec,
                        AudioCodec = GetString("audio-codec") ?? current.AudioCodec,
                        FrameRate = GetDouble("container-fps") ?? current.FrameRate,
                        FileSizeBytes = GetLong("file-size") ?? current.FileSizeBytes,
                    });
                }
                catch (Exception exception)
                {
                    UpdateState(state with
                    {
                        Status = PlaybackStatus.Error,
                        ErrorMessage = exception.Message,
                    });
                }
            }
        }
    }

    private void FreeRenderContext()
    {
        if (renderContext != IntPtr.Zero)
        {
            LibMpv.RenderContextSetUpdateCallback(renderContext, IntPtr.Zero, IntPtr.Zero);
            LibMpv.RenderContextFree(renderContext);
            renderContext = IntPtr.Zero;
        }

        if (renderCallbackHandle.IsAllocated)
        {
            renderCallbackHandle.Free();
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void OnRenderUpdate(IntPtr callbackContext)
    {
        try
        {
            if (GCHandle.FromIntPtr(callbackContext).Target is MpvPlayer player)
            {
                player.VideoFrameRequested?.Invoke(player, EventArgs.Empty);
            }
        }
        catch
        {
            // Native callbacks must never propagate managed exceptions.
        }
    }

    private void UpdateState(PlayerState value)
    {
        state = value;
        StateChanged?.Invoke(this, value);
    }

    private void SetOption(string name, string value)
    {
        LibMpv.Check(LibMpv.SetOptionString(handle, name, value));
    }

    private void SetProperty(string name, double value)
    {
        SetPropertyString(name, value.ToString("R", CultureInfo.InvariantCulture));
    }

    private void SetPropertyString(string name, string value)
    {
        LibMpv.Check(LibMpv.SetPropertyString(handle, name, value));
    }

    private string? GetString(string name)
    {
        return LibMpv.GetPropertyString(handle, name);
    }

    private double? GetDouble(string name)
    {
        return double.TryParse(
            GetString(name),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var value) && double.IsFinite(value) ? value : null;
    }

    private int? GetInt(string name)
    {
        return int.TryParse(GetString(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    private long? GetLong(string name)
    {
        return long.TryParse(GetString(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    private static string GetTitleFromSource(string source)
    {
        return new MediaItem(source).Title;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
    }
}
