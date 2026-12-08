using System.ComponentModel;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using Winna.App.ViewModels;
using Winna.Core.Playback;
using WinRT.Interop;

namespace Winna.App;

public sealed partial class MainWindow : Window
{
    private readonly string[] initialFiles;
    private bool isFullscreen;
    private bool isMiniPlayer;
    private SettingsWindow? settingsWindow;
    private SubtitleSearchWindow? subtitleSearchWindow;

    public MainWindow(IEnumerable<string>? initialFiles = null)
    {
        this.initialFiles = initialFiles?.Where(source => !source.StartsWith("--", StringComparison.Ordinal)).ToArray() ?? [];
        InitializeComponent();
        Root.RequestedTheme = ElementTheme.Dark;
        ViewModel = new MainViewModel(DispatcherQueue);
        Root.DataContext = ViewModel;
        Title = ViewModel.WindowTitle;
        TrySetWindowIcon();
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1100, 720));
        Root.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(Root_KeyDown), true);
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        VideoSurface.RenderFailed += exception => ViewModel.ReportError(exception.Message);
        VideoSurface.RenderRecovered += ViewModel.ClearRendererError;
        Root.Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
    }

    internal MainViewModel ViewModel { get; }

    internal Task OpenExternalSourcesAsync(IEnumerable<string> sources)
    {
        Activate();
        return ViewModel.OpenFilesAsync(sources);
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel.NativePlayer is { } player)
        {
            try
            {
                VideoSurface.Attach(player);
            }
            catch (Exception exception)
            {
                ViewModel.ReportError(exception.Message);
            }
        }

        if (initialFiles.Length > 0)
        {
            await ViewModel.OpenFilesAsync(initialFiles);
        }
    }

    private async void OpenFiles_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        var files = await picker.PickMultipleFilesAsync();
        if (files.Count > 0)
        {
            await ViewModel.OpenFilesAsync(files.Select(file => file.Path));
        }
    }

    private async void LoadSubtitle_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        foreach (var extension in new[] { ".srt", ".ass", ".ssa", ".vtt", ".sub" })
        {
            picker.FileTypeFilter.Add(extension);
        }

        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        if (await picker.PickSingleFileAsync() is { } file)
        {
            await ViewModel.LoadSubtitleAsync(file.Path);
        }
    }

    private async void AddToPlaylist_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        var files = await picker.PickMultipleFilesAsync();
        if (files.Count > 0)
        {
            await ViewModel.EnqueueFilesAsync(files.Select(file => file.Path));
        }
    }

    private async void RemovePlaylist_Click(object sender, RoutedEventArgs e)
    {
        var selected = PlaylistList.SelectedItems.OfType<MediaItem>().ToArray();
        await ViewModel.RemovePlaylistItemsAsync(selected);
    }

    private async void AudioDelayDown_Click(object sender, RoutedEventArgs e) => await ViewModel.AdjustAudioDelayAsync(-0.5);

    private async void AudioDelayUp_Click(object sender, RoutedEventArgs e) => await ViewModel.AdjustAudioDelayAsync(0.5);

    private async void SubtitleDelayDown_Click(object sender, RoutedEventArgs e) => await ViewModel.AdjustSubtitleDelayAsync(-0.5);

    private async void SubtitleDelayUp_Click(object sender, RoutedEventArgs e) => await ViewModel.AdjustSubtitleDelayAsync(0.5);

    private async void Playlist_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is MediaItem item)
        {
            await ViewModel.OpenPlaylistItemAsync(item);
        }
    }

    private async void History_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is HistoryEntry entry)
        {
            await ViewModel.OpenHistoryItemAsync(entry);
        }
    }

    private async void Chapter_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is PlaybackChapter chapter)
        {
            await ViewModel.OpenChapterAsync(chapter);
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (settingsWindow is null)
        {
            settingsWindow = new SettingsWindow(ViewModel);
            settingsWindow.Closed += (_, _) => settingsWindow = null;
        }

        settingsWindow.Activate();
    }

    private void SearchSubtitles_Click(object sender, RoutedEventArgs e)
    {
        if (subtitleSearchWindow is null)
        {
            subtitleSearchWindow = new SubtitleSearchWindow(ViewModel);
            subtitleSearchWindow.Closed += (_, _) => subtitleSearchWindow = null;
        }

        subtitleSearchWindow.Activate();
    }

    private void PlaylistToggle_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.IsPlaylistVisible = !ViewModel.IsPlaylistVisible;
    }

    private void Fullscreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void MiniPlayer_Click(object sender, RoutedEventArgs e) => ToggleMiniPlayer();

    private void VideoArea_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        ToggleFullscreen();
        e.Handled = true;
    }

    private void ContentArea_DragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Open with Winna";
        }
    }

    private async void ContentArea_Drop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var items = await e.DataView.GetStorageItemsAsync();
        var paths = items.OfType<StorageFile>().Select(file => file.Path).ToArray();
        if (paths.Length > 0)
        {
            if (ViewModel.Playlist.Count == 0)
            {
                await ViewModel.OpenFilesAsync(paths);
            }
            else
            {
                await ViewModel.EnqueueFilesAsync(paths);
            }
        }
    }

    private async void Root_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        var controlDown = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0;
        var focusedElement = FocusManager.GetFocusedElement();
        var isEditingControl = focusedElement is ComboBox or Slider or TextBox;
        switch (e.Key)
        {
            case VirtualKey.Space when !isEditingControl:
                ViewModel.TogglePauseCommand.Execute(null);
                break;
            case VirtualKey.O when controlDown:
                OpenFiles_Click(this, new RoutedEventArgs());
                break;
            case VirtualKey.S when controlDown:
                ViewModel.ScreenshotCommand.Execute(null);
                break;
            case VirtualKey.Left when !isEditingControl:
                await ViewModel.SeekByAsync(-5);
                break;
            case VirtualKey.Right when !isEditingControl:
                await ViewModel.SeekByAsync(5);
                break;
            case VirtualKey.Up when !isEditingControl:
                ViewModel.Volume = Math.Min(100, ViewModel.Volume + 5);
                break;
            case VirtualKey.Down when !isEditingControl:
                ViewModel.Volume = Math.Max(0, ViewModel.Volume - 5);
                break;
            case VirtualKey.L when !isEditingControl:
                ViewModel.IsPlaylistVisible = !ViewModel.IsPlaylistVisible;
                break;
            case VirtualKey.F11:
                ToggleFullscreen();
                break;
            case VirtualKey.M when controlDown:
                ToggleMiniPlayer();
                break;
            case VirtualKey.Escape when isFullscreen:
                ToggleFullscreen();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void TrySetWindowIcon()
    {
        var iconPath = Path.Combine(AppContext.BaseDirectory, "winna.ico");
        try
        {
            if (File.Exists(iconPath))
            {
                AppWindow.SetIcon(iconPath);
            }
        }
        catch (Exception exception)
        {
            AppLog.Error("Window.Icon", exception);
        }
    }

    private void ToggleFullscreen()
    {
        if (isMiniPlayer)
        {
            isMiniPlayer = false;
            AppWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
            AppWindow.Resize(new Windows.Graphics.SizeInt32(1100, 720));
        }

        isFullscreen = !isFullscreen;
        AppWindow.SetPresenter(isFullscreen ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Overlapped);
    }

    private void ToggleMiniPlayer()
    {
        if (isFullscreen)
        {
            isFullscreen = false;
            AppWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
        }

        isMiniPlayer = !isMiniPlayer;
        try
        {
            AppWindow.SetPresenter(isMiniPlayer ? AppWindowPresenterKind.CompactOverlay : AppWindowPresenterKind.Overlapped);
            AppWindow.Resize(new Windows.Graphics.SizeInt32(isMiniPlayer ? 520 : 1100, isMiniPlayer ? 340 : 720));
        }
        catch (Exception exception)
        {
            isMiniPlayer = false;
            AppLog.Error("Window.MiniPlayer", exception);
            ViewModel.ReportError("Compact overlay is not supported by this system.");
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.WindowTitle))
        {
            Title = ViewModel.WindowTitle;
        }
    }

    private async void MainWindow_Closed(object sender, WindowEventArgs args)
    {
        settingsWindow?.Close();
        settingsWindow = null;
        subtitleSearchWindow?.Close();
        subtitleSearchWindow = null;
        try
        {
            VideoSurface.DisposeNativeResources();
        }
        catch (Exception exception)
        {
            AppLog.Error("VideoSurface.Dispose", exception);
        }

        try
        {
            await ViewModel.DisposeAsync();
        }
        catch (Exception exception)
        {
            AppLog.Error("Player.Dispose", exception);
        }
    }
}
