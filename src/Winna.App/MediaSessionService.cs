using Microsoft.UI.Dispatching;
using Winna.App.ViewModels;
using Winna.Core.Playback;
using Windows.Media;
using Windows.Media.Playback;

namespace Winna.App;

internal sealed class MediaSessionService : IDisposable
{
    private readonly MainViewModel viewModel;
    private readonly DispatcherQueue dispatcher;
    private readonly MediaPlayer mediaPlayer = new();
    private readonly SystemMediaTransportControls controls;
    private string lastTitle = string.Empty;

    internal MediaSessionService(MainViewModel viewModel, DispatcherQueue dispatcher)
    {
        this.viewModel = viewModel;
        this.dispatcher = dispatcher;
        controls = mediaPlayer.SystemMediaTransportControls;
        controls.IsEnabled = true;
        controls.IsPlayEnabled = true;
        controls.IsPauseEnabled = true;
        controls.IsStopEnabled = true;
        controls.IsNextEnabled = true;
        controls.IsPreviousEnabled = true;
        controls.ButtonPressed += Controls_ButtonPressed;
        controls.PlaybackPositionChangeRequested += Controls_PositionChangeRequested;
        viewModel.PlaybackStateApplied += ViewModel_PlaybackStateApplied;
    }

    public void Dispose()
    {
        viewModel.PlaybackStateApplied -= ViewModel_PlaybackStateApplied;
        controls.ButtonPressed -= Controls_ButtonPressed;
        controls.PlaybackPositionChangeRequested -= Controls_PositionChangeRequested;
        controls.IsEnabled = false;
        mediaPlayer.Dispose();
    }

    private void ViewModel_PlaybackStateApplied(object? sender, PlayerState state) => UpdateState(state);

    private void UpdateState(PlayerState state)
    {
        try
        {
            controls.PlaybackStatus = state.Status switch
            {
                PlaybackStatus.Playing => MediaPlaybackStatus.Playing,
                PlaybackStatus.Paused => MediaPlaybackStatus.Paused,
                PlaybackStatus.Loading or PlaybackStatus.Stopped or PlaybackStatus.Ended => MediaPlaybackStatus.Stopped,
                _ => MediaPlaybackStatus.Closed,
            };
            controls.IsNextEnabled = viewModel.HasMultiplePlaylistItems;
            controls.IsPreviousEnabled = viewModel.HasMultiplePlaylistItems;

            var title = string.IsNullOrEmpty(state.MediaTitle) ? "Winna" : state.MediaTitle;
            if (title != lastTitle)
            {
                lastTitle = title;
                var updater = controls.DisplayUpdater;
                updater.Type = MediaPlaybackType.Video;
                updater.VideoProperties.Title = title;
                updater.VideoProperties.Subtitle = "Winna";
                updater.Update();
            }

            controls.UpdateTimelineProperties(new SystemMediaTransportControlsTimelineProperties
            {
                StartTime = TimeSpan.Zero,
                EndTime = TimeSpan.FromSeconds(Math.Max(0, state.DurationSeconds)),
                Position = TimeSpan.FromSeconds(Math.Max(0, state.PositionSeconds)),
            });
        }
        catch (Exception exception)
        {
            AppLog.Error("MediaSession.Update", exception);
        }
    }

    private void Controls_ButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        dispatcher.TryEnqueue(() =>
        {
            try
            {
                switch (args.Button)
                {
                    case SystemMediaTransportControlsButton.Play:
                        if (viewModel.PlaybackStatus != PlaybackStatus.Playing)
                        {
                            viewModel.TogglePauseCommand.Execute(null);
                        }

                        break;
                    case SystemMediaTransportControlsButton.Pause:
                        if (viewModel.PlaybackStatus == PlaybackStatus.Playing)
                        {
                            viewModel.TogglePauseCommand.Execute(null);
                        }

                        break;
                    case SystemMediaTransportControlsButton.Stop:
                        viewModel.StopCommand.Execute(null);
                        break;
                    case SystemMediaTransportControlsButton.Next:
                        viewModel.NextCommand.Execute(null);
                        break;
                    case SystemMediaTransportControlsButton.Previous:
                        viewModel.PreviousCommand.Execute(null);
                        break;
                }
            }
            catch (Exception exception)
            {
                AppLog.Error("MediaSession.Button", exception);
            }
        });
    }

    private void Controls_PositionChangeRequested(
        SystemMediaTransportControls sender,
        PlaybackPositionChangeRequestedEventArgs args)
    {
        dispatcher.TryEnqueue(() => _ = viewModel.SeekToAsync(args.RequestedPlaybackPosition.TotalSeconds));
    }
}
