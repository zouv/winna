using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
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
    private const string PlaylistTab = "playlist";
    private const double SidebarWidth = 360;

    private const double TopToolsRevealWidth = 100;

    private readonly string[] initialFiles;
    private readonly HashSet<ListViewBase> dropTargetLists = new();
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? chromeHideTimer;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? dropOverlayHideTimer;
    private bool isFullscreen;
    private bool isMiniPlayer;
    private bool sidebarIsOpen;
    private bool sidebarVisibleBeforeMiniPlayer;
    private bool chromeIsVisible = true;
    private bool playbackBarShown;
    private bool pointerOverOsc;
    private bool dragPending;
    private bool windowDragging;
    private bool dragPointerCaptured;
    private bool seeking;
    private bool appMenuOpen;
    private bool topToolsVisible;
    private bool titleBarShown = true;
    private bool customChrome;
    private bool dropTargetsInitialized;
    private bool dropTargetsRefreshPending;
    private double dragThreshold;
    private FrameworkElement? dragSource;
    private Windows.Foundation.Point dragOrigin;
    private NativePoint dragCursorOrigin;
    private NativeRect dragWindowOrigin;
    private string currentSidebarTab = PlaylistTab;
    private string lastQuickSettingsTab = "video";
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
        ConfigureCustomChrome();
        AppWindow.Changed += (_, _) => UpdateMaximizeRestoreVisual();
        chromeHideTimer = DispatcherQueue.CreateTimer();
        chromeHideTimer.Interval = TimeSpan.FromMilliseconds(2800);
        chromeHideTimer.IsRepeating = false;
        chromeHideTimer.Tick += (_, _) => HideChrome();
        dropOverlayHideTimer = DispatcherQueue.CreateTimer();
        dropOverlayHideTimer.Interval = TimeSpan.FromMilliseconds(120);
        dropOverlayHideTimer.IsRepeating = false;
        dropOverlayHideTimer.Tick += (_, _) => HideDropOverlay();
        Root.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(Root_KeyDown), true);
        Root.AllowDrop = true;
        Root.AddHandler(UIElement.DragEnterEvent, new DragEventHandler(ContentArea_DragOver), true);
        Root.AddHandler(UIElement.DragOverEvent, new DragEventHandler(ContentArea_DragOver), true);
        Root.AddHandler(UIElement.DragLeaveEvent, new DragEventHandler(ContentArea_DragLeave), true);
        Root.AddHandler(UIElement.DropEvent, new DragEventHandler(ContentArea_Drop), true);
        ViewModel.Playlist.CollectionChanged += (_, _) => ScheduleDropTargetRefresh();
        ViewModel.History.CollectionChanged += (_, _) => ScheduleDropTargetRefresh();
        VideoHost.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(VideoHost_PointerPressed), true);
        VideoHost.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(VideoHost_PointerMoved), true);
        VideoHost.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(VideoHost_PointerReleased), true);
        VideoHost.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(VideoHost_PointerReleased), true);
        VideoHost.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(VideoHost_PointerReleased), true);
        VideoHost.AddHandler(UIElement.PointerExitedEvent, new PointerEventHandler(VideoHost_PointerExited), true);
        OscPanel.SizeChanged += (_, _) => UpdateSeekBarPosition();
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        TryEnableDarkTitleBar();
        VideoSurface.RenderFailed += exception => ViewModel.ReportError(exception.Message);
        VideoSurface.RenderRecovered += ViewModel.ClearRendererError;
        Root.Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
    }

    internal MainViewModel ViewModel { get; }

    /// <summary>移除系统标题栏与命令按钮，改用标题栏覆盖层中的自绘命令。</summary>
    private void ConfigureCustomChrome()
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter)
        {
            return;
        }

        try
        {
            presenter.SetBorderAndTitleBar(true, false);
            customChrome = true;
            WindowCommands.Visibility = Visibility.Visible;
        }
        catch (Exception exception)
        {
            customChrome = false;
            WindowCommands.Visibility = Visibility.Collapsed;
            ExtendsContentIntoTitleBar = true;
            AppLog.Error("Window.CustomChrome", exception);
        }
    }

    private void UpdateMaximizeRestoreVisual()
    {
        if (!customChrome)
        {
            return;
        }

        var maximized = IsZoomed(WindowNative.GetWindowHandle(this));
        MaximizeIcon.Glyph = Glyph(maximized ? 0xE923 : 0xE922);
        var name = maximized ? "还原" : "最大化";
        ToolTipService.SetToolTip(MaximizeButton, name);
        AutomationProperties.SetName(MaximizeButton, name);
    }

    private static string Glyph(int codePoint) => ((char)codePoint).ToString();

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.Minimize();
        }
    }

    private void MaximizeRestore_Click(object sender, RoutedEventArgs e)
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter)
        {
            return;
        }

        if (IsZoomed(WindowNative.GetWindowHandle(this)))
        {
            presenter.Restore();
        }
        else
        {
            presenter.Maximize();
        }

        UpdateMaximizeRestoreVisual();
    }

    private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

    internal Task OpenExternalSourcesAsync(IEnumerable<string> sources)
    {
        Activate();
        return ViewModel.OpenFilesAsync(sources);
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        InitializeDropTargets();
        UpdateSidebar(animate: false);
        UpdateTitleBarForWindowMode();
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

    private void AppIconButton_Click(object sender, RoutedEventArgs e) => ShowAppMenu();

    private void AppIconButton_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Down)
        {
            ShowAppMenu();
            e.Handled = true;
        }
    }

    private void AppIconButton_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        ShowAppMenu();
        e.Handled = true;
    }

    /// <summary>菜单顶部对齐应用图标底部，左侧对齐应用面板左边框。</summary>
    private void ShowAppMenu()
    {
        var options = new FlyoutShowOptions
        {
            Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft,
            Position = new Windows.Foundation.Point(0, 32),
        };
        AppMenuFlyout.ShowAt(AppTitleBar, options);
    }

    private void AppMenuFlyout_Opening(object sender, object e)
    {
        appMenuOpen = true;
        IncognitoMenuItem.IsChecked = ViewModel.IsIncognito;
        RecentMenu.Items.Clear();
        if (ViewModel.IsIncognito)
        {
            RecentMenu.Items.Add(new MenuFlyoutItem { Text = "（无痕模式中，不记录最近打开）", IsEnabled = false });
            return;
        }

        if (ViewModel.History.Count == 0)
        {
            RecentMenu.Items.Add(new MenuFlyoutItem { Text = "(暂无最近播放)", IsEnabled = false });
            return;
        }

        foreach (var entry in ViewModel.History.Take(10))
        {
            var item = new MenuFlyoutItem { Text = entry.Title };
            ToolTipService.SetToolTip(item, entry.ProgressText);
            item.Click += async (_, _) => await ViewModel.OpenHistoryItemAsync(entry);
            RecentMenu.Items.Add(item);
        }
    }

    private void Incognito_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.IsIncognito = IncognitoMenuItem.IsChecked;
    }

    private void AppMenuFlyout_Closed(object sender, object e)
    {
        appMenuOpen = false;
        if (!IsCursorInsideWindow())
        {
            UpdateTopToolsVisibility(false);
            if (HasMedia)
            {
                HideChrome();
            }
        }
    }

    private async void About_Click(object sender, RoutedEventArgs e)
    {
        var icon = new Image
        {
            Width = 64,
            Height = 64,
            Source = new BitmapImage(new Uri("ms-appx:///winna-128.png")),
        };
        var versionRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
        };
        versionRow.Children.Add(new TextBlock
        {
            Text = ViewModel.AppVersionText,
            FontSize = 12,
            Opacity = 0.75,
            VerticalAlignment = VerticalAlignment.Center,
        });
        versionRow.Children.Add(new TextBlock
        {
            Text = "@zouv",
            FontSize = 12,
            Opacity = 0.75,
            VerticalAlignment = VerticalAlignment.Center,
        });
        var info = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock
        {
            Text = ViewModel.ProductName,
            FontSize = 20,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        });
        info.Children.Add(versionRow);
        info.Children.Add(new TextBlock
        {
            Text = "Windows media player powered by libmpv.",
            FontSize = 12,
            Opacity = 0.65,
        });
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 16,
            MaxWidth = 420,
        };
        content.Children.Add(icon);
        content.Children.Add(info);

        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = "关于 Winna",
            Content = content,
            CloseButtonText = "关闭",
            DefaultButton = ContentDialogButton.Close,
        };
        await dialog.ShowAsync();
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void BottomSeekBar_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!HasMedia)
        {
            return;
        }

        var point = e.GetCurrentPoint(BottomSeekBar);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        seeking = true;
        BottomSeekBar.CapturePointer(e.Pointer);
        SeekToPointer(point.Position.X);
        e.Handled = true;
    }

    private void BottomSeekBar_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!seeking)
        {
            return;
        }

        var point = e.GetCurrentPoint(BottomSeekBar);
        if (!point.Properties.IsLeftButtonPressed)
        {
            EndSeek(e.Pointer);
            return;
        }

        SeekToPointer(point.Position.X);
        e.Handled = true;
    }

    private void BottomSeekBar_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!seeking)
        {
            return;
        }

        EndSeek(e.Pointer);
        e.Handled = true;
    }

    private void EndSeek(Pointer pointer)
    {
        seeking = false;
        BottomSeekBar.ReleasePointerCapture(pointer);
    }

    private void SeekToPointer(double x)
    {
        var width = BottomSeekBar.ActualWidth;
        if (!HasMedia || width <= 0)
        {
            return;
        }

        ViewModel.Position = Math.Clamp(x / width, 0, 1) * 1000;
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (settingsWindow is null)
        {
            settingsWindow = new SettingsWindow(ViewModel);
            settingsWindow.Closed += (_, _) => settingsWindow = null;
        }

        var mainSize = AppWindow.Size;
        var settingsSize = settingsWindow.AppWindow.Size;
        settingsWindow.AppWindow.Move(new Windows.Graphics.PointInt32(
            AppWindow.Position.X + Math.Max(0, (mainSize.Width - settingsSize.Width) / 2),
            AppWindow.Position.Y + Math.Max(0, (mainSize.Height - settingsSize.Height) / 2)));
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
        if (sidebarIsOpen && currentSidebarTab == PlaylistTab)
        {
            ViewModel.IsPlaylistVisible = false;
        }
        else
        {
            OpenSidebar(PlaylistTab);
        }
    }

    private void QuickSettings_Click(object sender, RoutedEventArgs e)
    {
        if (sidebarIsOpen && IsQuickSettingsTab(currentSidebarTab))
        {
            ViewModel.IsPlaylistVisible = false;
        }
        else
        {
            OpenSidebar(lastQuickSettingsTab);
        }
    }

    private void SidebarClose_Click(object sender, RoutedEventArgs e) => ViewModel.IsPlaylistVisible = false;

    private void SidebarTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tab })
        {
            return;
        }

        SelectSidebarPane(tab);
        if (!ViewModel.IsPlaylistVisible)
        {
            ViewModel.IsPlaylistVisible = true;
        }
    }

    private void Mute_Click(object sender, RoutedEventArgs e) => ViewModel.ToggleMute();

    private async void OpenUrl_Click(object sender, RoutedEventArgs e)
    {
        var input = new TextBox
        {
            PlaceholderText = "https://example.com/video.m3u8",
            MinWidth = 360,
        };
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = "Open URL",
            Content = input,
            PrimaryButtonText = "Open",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var text = input.Text.Trim();
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            ViewModel.ReportError("Enter a valid http or https URL.");
            return;
        }

        await ViewModel.OpenFilesAsync(new[] { uri.ToString() });
        ShowChrome();
    }

    private void TitleBarDragRegion_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && IsInteractiveSource(source))
        {
            return;
        }

        BeginDragCandidate(TitleBarDragRegion, e, 4);
    }

    private void TitleBarDragRegion_PointerMoved(object sender, PointerRoutedEventArgs e) => UpdateDragCandidate(e);

    private void TitleBarDragRegion_PointerReleased(object sender, PointerRoutedEventArgs e) => EndWindowDrag();

    private void TitleBarDragRegion_PointerExited(object sender, PointerRoutedEventArgs e) => CancelPendingDrag();

    private void TitleBarDragRegion_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if ((e.OriginalSource is DependencyObject source && IsInteractiveSource(source))
            || isFullscreen
            || isMiniPlayer
            || AppWindow.Presenter is not OverlappedPresenter presenter)
        {
            return;
        }

        if (IsZoomed(WindowNative.GetWindowHandle(this)))
        {
            presenter.Restore();
        }
        else
        {
            presenter.Maximize();
        }

        UpdateMaximizeRestoreVisual();
        e.Handled = true;
    }

    private void Root_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        UpdateTopToolsFromPointer(e.GetCurrentPoint(Root).Position.X);
        ShowChrome();
    }

    private void Root_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        UpdateTopToolsFromPointer(e.GetCurrentPoint(Root).Position.X);
        ShowChrome();
    }

    private void UpdateTopToolsFromPointer(double x)
    {
        var rightEdge = Root.ActualWidth - (sidebarIsOpen ? SidebarWidth : 0);
        UpdateTopToolsVisibility(x >= rightEdge - TopToolsRevealWidth);
    }

    private void Root_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (appMenuOpen || IsCursorInsideWindow())
        {
            return;
        }

        pointerOverOsc = false;
        UpdateTopToolsVisibility(false);
        if (HasMedia)
        {
            HideChrome();
        }
    }

    /// <summary>播放区（含欢迎页空白区域）左键按住并移动即拖动窗口，松开结束。</summary>
    private void VideoHost_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (isFullscreen)
        {
            return;
        }

        if (e.OriginalSource is DependencyObject source)
        {
            if (IsDescendantOf(source, OscPanel)
                || IsDescendantOf(source, BottomSeekBar)
                || IsDescendantOf(source, TopTools)
                || IsInteractiveSource(source))
            {
                return;
            }
        }

        BeginDragCandidate(VideoHost, e, 4);
    }

    private void VideoHost_PointerMoved(object sender, PointerRoutedEventArgs e) => UpdateDragCandidate(e);

    private void VideoHost_PointerReleased(object sender, PointerRoutedEventArgs e) => EndWindowDrag();

    private void VideoHost_PointerExited(object sender, PointerRoutedEventArgs e) => CancelPendingDrag();

    private void BeginDragCandidate(FrameworkElement source, PointerRoutedEventArgs e, double threshold)
    {
        var point = e.GetCurrentPoint(source);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        var handle = WindowNative.GetWindowHandle(this);
        if (!GetCursorPos(out dragCursorOrigin) || !GetWindowRect(handle, out dragWindowOrigin))
        {
            return;
        }

        dragSource = source;
        dragOrigin = point.Position;
        dragThreshold = threshold;
        dragPending = true;
        dragPointerCaptured = source.CapturePointer(e.Pointer);
        chromeHideTimer?.Stop();
    }

    private void UpdateDragCandidate(PointerRoutedEventArgs e)
    {
        if ((!dragPending && !windowDragging) || dragSource is null)
        {
            return;
        }

        var point = e.GetCurrentPoint(dragSource);
        if (!point.Properties.IsLeftButtonPressed)
        {
            EndWindowDrag();
            return;
        }

        if (!windowDragging)
        {
            if (Math.Abs(point.Position.X - dragOrigin.X) <= dragThreshold
                && Math.Abs(point.Position.Y - dragOrigin.Y) <= dragThreshold)
            {
                return;
            }

            var handle = WindowNative.GetWindowHandle(this);
            if (IsZoomed(handle) && AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.Restore();
                GetWindowRect(handle, out dragWindowOrigin);
                GetCursorPos(out dragCursorOrigin);
            }

            dragPending = false;
            windowDragging = true;
        }

        ApplyWindowDragPosition();
    }

    private void ApplyWindowDragPosition()
    {
        if (!GetCursorPos(out var cursor))
        {
            return;
        }

        var handle = WindowNative.GetWindowHandle(this);
        SetWindowPos(
            handle,
            IntPtr.Zero,
            dragWindowOrigin.Left + cursor.X - dragCursorOrigin.X,
            dragWindowOrigin.Top + cursor.Y - dragCursorOrigin.Y,
            0,
            0,
            SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    private void EndWindowDrag()
    {
        var source = dragSource;
        dragSource = null;
        dragPending = false;
        windowDragging = false;
        dragPointerCaptured = false;
        source?.ReleasePointerCaptures();
        if (HasMedia)
        {
            ShowChrome();
        }
    }

    private void CancelPendingDrag()
    {
        if (!windowDragging && !dragPointerCaptured)
        {
            dragPending = false;
            dragSource = null;
        }
    }

    private void OscPanel_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        pointerOverOsc = true;
        chromeHideTimer?.Stop();
        ShowChrome();
    }

    private void OscPanel_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        pointerOverOsc = false;
        ScheduleChromeHide();
    }

    private void Fullscreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void MiniPlayer_Click(object sender, RoutedEventArgs e) => ToggleMiniPlayer();

    private void VideoArea_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        // 在播放工具栏、进度条或右上角工具上双击（例如快速连点按钮）不应触发全屏。
        if (e.OriginalSource is DependencyObject source
            && (IsDescendantOf(source, OscPanel)
                || IsDescendantOf(source, BottomSeekBar)
                || IsDescendantOf(source, TopTools)))
        {
            e.Handled = true;
            return;
        }

        ToggleFullscreen();
        e.Handled = true;
    }

    private static bool IsDescendantOf(DependencyObject source, DependencyObject ancestor)
    {
        for (var current = source; current is not null; current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>按钮、列表、滚动条、滑块等交互控件上的按下不触发窗口拖动。</summary>
    private bool IsInteractiveSource(DependencyObject source)
    {
        for (var current = source; current is not null; current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
        {
            // Root 之上还有 WinUI 窗口内部包装的 ScrollViewer，不能把窗口自身内容当成交互控件。
            if (ReferenceEquals(current, Root))
            {
                return false;
            }

            if (current is ButtonBase
                or ListViewBase
                or ListViewItem
                or GridViewItem
                or Slider
                or ScrollViewer
                or TextBox
                or ComboBox
                or InfoBar)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 让整棵可视树都能成为拖放目标：WinUI 只对指针下方的元素及其 AllowDrop 祖先派发拖放事件，
    /// 子元素（视频表面、欢迎页、工具栏、列表项等）未开启 AllowDrop 时拖放不会冒泡到根布局。
    /// </summary>
    private void InitializeDropTargets()
    {
        if (!dropTargetsInitialized)
        {
            dropTargetsInitialized = true;
            EnableDropTargets(Root);
        }

        foreach (var listView in FindDescendants<ListViewBase>(Root))
        {
            if (dropTargetLists.Add(listView))
            {
                listView.ContainerContentChanging += (_, args) =>
                {
                    if (args.ItemContainer is not { } container)
                    {
                        return;
                    }

                    EnableDropTargets(container);
                    container.Loaded -= ListItemContainer_Loaded;
                    container.Loaded += ListItemContainer_Loaded;
                };
            }
        }
    }

    private void ListItemContainer_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is DependencyObject container)
        {
            EnableDropTargets(container);
        }
    }

    /// <summary>合并同一轮播放列表 / 历史刷新里的多次集合事件，避免反复遍历可视树。</summary>
    private void ScheduleDropTargetRefresh()
    {
        if (dropTargetsRefreshPending)
        {
            return;
        }

        dropTargetsRefreshPending = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            dropTargetsRefreshPending = false;
            InitializeDropTargets();
            EnableDropTargets(Root);
        });
    }

    private static void EnableDropTargets(DependencyObject root)
    {
        if (root is UIElement element)
        {
            element.AllowDrop = true;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            EnableDropTargets(VisualTreeHelper.GetChild(root, i));
        }
    }

    private static IEnumerable<T> FindDescendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in FindDescendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    private void ContentArea_DragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            HideDropOverlay();
            return;
        }

        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "释放以在 Winna 中播放";
        e.DragUIOverride.IsCaptionVisible = true;
        e.DragUIOverride.IsContentVisible = false;
        e.Handled = true;
        ShowDropOverlay();
    }

    private void ContentArea_DragLeave(object sender, DragEventArgs e)
    {
        e.Handled = true;
        // 在子元素之间移动时也会触发 DragLeave；短暂延迟，若期间没有新的 DragOver（移出窗口或取消拖拽）再隐藏提示。
        dropOverlayHideTimer?.Stop();
        dropOverlayHideTimer?.Start();
    }

    private async void ContentArea_Drop(object sender, DragEventArgs e)
    {
        HideDropOverlay();
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        e.AcceptedOperation = DataPackageOperation.Copy;
        e.Handled = true;
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            var paths = items
                .OfType<StorageFile>()
                .Select(file => file.Path)
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .ToArray();
            if (paths.Length == 0)
            {
                return;
            }

            // 拖入影音文件视为“打开新文件”，替换播放列表并从第一个文件开始播放。
            await ViewModel.OpenFilesAsync(paths);
            ShowChrome();
        }
        catch (Exception exception)
        {
            AppLog.Error("Window.Drop", exception);
        }
    }

    private void ShowDropOverlay()
    {
        dropOverlayHideTimer?.Stop();
        if (DropOverlay.Visibility != Visibility.Visible)
        {
            DropOverlay.Visibility = Visibility.Visible;
        }
    }

    private void HideDropOverlay()
    {
        dropOverlayHideTimer?.Stop();
        if (DropOverlay.Visibility != Visibility.Collapsed)
        {
            DropOverlay.Visibility = Visibility.Collapsed;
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
                TogglePlaylistSidebar();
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

    private static bool IsQuickSettingsTab(string tab) => tab is "video" or "audio" or "subtitles";

    private bool HasMedia => ViewModel.MediaVisibility == Visibility.Visible;

    private void TogglePlaylistSidebar()
    {
        if (sidebarIsOpen && currentSidebarTab == PlaylistTab)
        {
            ViewModel.IsPlaylistVisible = false;
        }
        else
        {
            OpenSidebar(PlaylistTab);
        }
    }

    private void OpenSidebar(string tab)
    {
        SelectSidebarPane(tab);
        if (!ViewModel.IsPlaylistVisible)
        {
            ViewModel.IsPlaylistVisible = true;
        }
        else
        {
            UpdateSidebar(animate: true);
        }
    }

    private void SelectSidebarPane(string tab)
    {
        currentSidebarTab = tab;
        if (IsQuickSettingsTab(tab))
        {
            lastQuickSettingsTab = tab;
        }

        PanePlaylist.Visibility = tab == PlaylistTab ? Visibility.Visible : Visibility.Collapsed;
        PaneChapters.Visibility = tab == "chapters" ? Visibility.Visible : Visibility.Collapsed;
        PaneHistory.Visibility = tab == "history" ? Visibility.Visible : Visibility.Collapsed;
        PaneVideo.Visibility = tab == "video" ? Visibility.Visible : Visibility.Collapsed;
        PaneAudio.Visibility = tab == "audio" ? Visibility.Visible : Visibility.Collapsed;
        PaneSubtitles.Visibility = tab == "subtitles" ? Visibility.Visible : Visibility.Collapsed;

        foreach (var button in SidebarTabs.Children.OfType<RadioButton>())
        {
            button.IsChecked = string.Equals(button.Tag as string, tab, StringComparison.OrdinalIgnoreCase);
        }

        UpdateChromeToggles();
    }

    private void UpdateChromeToggles()
    {
        var playlistActive = sidebarIsOpen && currentSidebarTab == PlaylistTab;
        var quickSettingsActive = sidebarIsOpen && IsQuickSettingsTab(currentSidebarTab);
        PlaylistToggle.IsChecked = playlistActive;
        QuickSettingsToggle.IsChecked = quickSettingsActive;
        TopPlaylistToggle.IsChecked = playlistActive;
        TopQuickSettingsToggle.IsChecked = quickSettingsActive;
    }

    /// <summary>侧边栏打开时把标题、欢迎页与 OSC 让到可见视频区域内，避免被覆盖层挡住。</summary>
    private void UpdateOverlayInsets(bool sidebarOpen)
    {
        var right = sidebarOpen ? SidebarWidth : 0;
        OscPanel.Margin = new Thickness(0, 0, right, 0);
        WelcomePanel.Margin = new Thickness(0, 0, right, 0);
        UpdateSeekBarPosition();
        UpdateTopToolsMargin();
    }

    /// <summary>右上角工具位于标题栏下方，位置不随标题栏显隐跳动。</summary>
    private void UpdateTopToolsMargin()
    {
        var right = sidebarIsOpen ? SidebarWidth : 0;
        TopTools.Margin = new Thickness(0, 48, right + 12, 0);
    }

    /// <summary>侧边栏以 IINA 的方式从右侧滑入 / 滑出；动画结束后再折叠，避免布局残留。</summary>
    private void UpdateSidebar(bool animate)
    {
        var open = ViewModel.IsPlaylistVisible;
        UpdateOverlayInsets(open);
        SelectSidebarPane(currentSidebarTab);
        if (open)
        {
            SidebarHost.Visibility = Visibility.Visible;
            SidebarHost.IsHitTestVisible = true;
            ScheduleDropTargetRefresh();
        }

        if (sidebarIsOpen == open)
        {
            UpdateChromeToggles();
            return;
        }

        sidebarIsOpen = open;
        UpdateOverlayInsets(open);
        UpdateTitleBarVisibility(chromeIsVisible);
        UpdateChromeToggles();

        var animation = new DoubleAnimation
        {
            To = open ? 0 : SidebarWidth,
            Duration = new Duration(TimeSpan.FromMilliseconds(animate ? 240 : 0)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
        };
        Storyboard.SetTarget(animation, SidebarTransform);
        Storyboard.SetTargetProperty(animation, "TranslateX");
        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        if (!open)
        {
            storyboard.Completed += (_, _) =>
            {
                if (!sidebarIsOpen)
                {
                    SidebarHost.Visibility = Visibility.Collapsed;
                    SidebarHost.IsHitTestVisible = false;
                }
            };
        }

        storyboard.Begin();
    }

    private void ShowChrome()
    {
        if (!HasMedia)
        {
            return;
        }

        chromeHideTimer?.Stop();
        chromeIsVisible = true;
        UpdatePlaybackBarVisibility(true);
        UpdateTitleBarVisibility(true);
        ScheduleChromeHide();
    }

    private void ScheduleChromeHide()
    {
        if (!HasMedia || pointerOverOsc || appMenuOpen || dragPending || windowDragging)
        {
            return;
        }

        if (!ViewModel.AutoHidePlaybackBar && !ViewModel.AutoHideTitleBar)
        {
            return;
        }

        chromeHideTimer?.Stop();
        chromeHideTimer?.Start();
    }

    private void HideChrome()
    {
        if (!HasMedia || pointerOverOsc || appMenuOpen)
        {
            return;
        }

        chromeHideTimer?.Stop();
        chromeIsVisible = false;
        UpdatePlaybackBarVisibility(false);
        UpdateTitleBarVisibility(false);
    }

    /// <summary>播放工具栏是否随鼠标显隐；关闭自动隐藏时在媒体存在期间常驻。</summary>
    private void UpdatePlaybackBarVisibility(bool chromeVisible)
    {
        var show = HasMedia && (!ViewModel.AutoHidePlaybackBar || chromeVisible);
        playbackBarShown = show;
        OscPanel.IsHitTestVisible = show;
        UpdateSeekBarPosition();
        var storyboard = new Storyboard();
        AddOpacityAnimation(storyboard, OscPanel, show ? 1 : 0, 160);
        storyboard.Begin();
    }

    /// <summary>工具栏显示时进度条移到工具栏顶部；隐藏时回到应用窗口底部。</summary>
    private void UpdateSeekBarPosition()
    {
        var right = sidebarIsOpen ? SidebarWidth : 0;
        var bottomOffset = playbackBarShown ? OscPanel.ActualHeight : 0;
        BottomSeekBar.Margin = new Thickness(0, 0, right, bottomOffset);
    }

    private static void AddOpacityAnimation(Storyboard storyboard, FrameworkElement element, double target, int durationMs)
    {
        var animation = new DoubleAnimation
        {
            To = target,
            Duration = new Duration(TimeSpan.FromMilliseconds(durationMs)),
            EnableDependentAnimation = true,
        };
        Storyboard.SetTarget(animation, element);
        Storyboard.SetTargetProperty(animation, "Opacity");
        storyboard.Children.Add(animation);
    }

    /// <summary>右上角侧边栏 / 快捷设置按钮只在鼠标靠近可见区域右边缘时出现。</summary>
    private void UpdateTopToolsVisibility(bool show)
    {
        var target = show && !isFullscreen && !isMiniPlayer;
        if (topToolsVisible == target)
        {
            return;
        }

        topToolsVisible = target;
        TopTools.IsHitTestVisible = target;
        var storyboard = new Storyboard();
        AddOpacityAnimation(storyboard, TopTools, target ? 1 : 0, 140);
        storyboard.Begin();
    }

    /// <summary>Windows 10 不会跟随 WinUI 深色主题绘制标题栏，用 DWM 属性强制深色。</summary>
    private void TryEnableDarkTitleBar()
    {
        try
        {
            var handle = WindowNative.GetWindowHandle(this);
            var enabled = 1;
            if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
            }
        }
        catch (Exception exception)
        {
            AppLog.Error("Window.DarkTitleBar", exception);
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(
        IntPtr window,
        IntPtr insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    /// <summary>鼠标是否仍位于应用窗口内（含非客户区）。用于区分“移到标题栏”和真正移出窗口。</summary>
    private bool IsCursorInsideWindow()
    {
        try
        {
            var handle = WindowNative.GetWindowHandle(this);
            if (!GetCursorPos(out var point) || !GetWindowRect(handle, out var rect))
            {
                return true;
            }

            return point.X >= rect.Left && point.X < rect.Right
                && point.Y >= rect.Top && point.Y < rect.Bottom;
        }
        catch
        {
            return true;
        }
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
        if (!isFullscreen)
        {
            ConfigureCustomChrome();
            UpdateMaximizeRestoreVisual();
        }

        UpdateTitleBarForWindowMode();
    }

    private void UpdateTitleBarForWindowMode()
    {
        if (customChrome)
        {
            WindowCommands.Visibility = Visibility.Visible;
            MinimizeButton.Visibility = isMiniPlayer ? Visibility.Collapsed : Visibility.Visible;
            MaximizeButton.Visibility = isMiniPlayer ? Visibility.Collapsed : Visibility.Visible;
        }

        UpdateTitleBarVisibility(chromeIsVisible);
        UpdateTopToolsVisibility(topToolsVisible);
    }

    /// <summary>
    /// 播放时标题栏随播放控件一起显示 / 隐藏；欢迎页、迷你播放器与全屏由窗口模式固定。
    /// </summary>
    private void UpdateTitleBarVisibility(bool chromeVisible)
    {
        var show = !isFullscreen
            && (!ViewModel.AutoHideTitleBar || !HasMedia || chromeVisible);
        titleBarShown = show;
        AppTitleBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        UpdateTopToolsMargin();
    }

    private void ToggleMiniPlayer()
    {
        if (isFullscreen)
        {
            isFullscreen = false;
            AppWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
        }

        if (!isMiniPlayer)
        {
            sidebarVisibleBeforeMiniPlayer = ViewModel.IsPlaylistVisible;
            ViewModel.IsPlaylistVisible = false;
        }

        isMiniPlayer = !isMiniPlayer;
        try
        {
            AppWindow.SetPresenter(isMiniPlayer ? AppWindowPresenterKind.CompactOverlay : AppWindowPresenterKind.Overlapped);
            AppWindow.Resize(new Windows.Graphics.SizeInt32(isMiniPlayer ? 520 : 1100, isMiniPlayer ? 340 : 720));
            if (!isMiniPlayer)
            {
                ConfigureCustomChrome();
                UpdateMaximizeRestoreVisual();
            }
        }
        catch (Exception exception)
        {
            isMiniPlayer = false;
            AppLog.Error("Window.MiniPlayer", exception);
            ViewModel.ReportError("Compact overlay is not supported by this system.");
        }

        UpdateTitleBarForWindowMode();
        if (!isMiniPlayer && sidebarVisibleBeforeMiniPlayer)
        {
            ViewModel.IsPlaylistVisible = true;
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.WindowTitle))
        {
            Title = ViewModel.WindowTitle;
        }
        else if (e.PropertyName == nameof(MainViewModel.IsPlaylistVisible))
        {
            UpdateSidebar(animate: true);
        }
        else if (e.PropertyName == nameof(MainViewModel.MediaVisibility))
        {
            if (HasMedia)
            {
                ShowChrome();
            }
            else
            {
                chromeHideTimer?.Stop();
                chromeIsVisible = true;
                UpdateTitleBarVisibility(true);
            }
        }
        else if (e.PropertyName == nameof(MainViewModel.AutoHideTitleBar))
        {
            UpdateTitleBarForWindowMode();
        }
        else if (e.PropertyName == nameof(MainViewModel.AutoHidePlaybackBar))
        {
            UpdatePlaybackBarVisibility(chromeIsVisible);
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
