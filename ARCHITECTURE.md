# 代码链路图谱 · winna

> 本文件给 AI（及人类）提供代码导航。改了结构、接口或关键数据流，同步更新本文件（见 AGENTS §1）。「AGENTS §x」指 `AGENTS.md`；不带前缀的 §x 指本文件。

## 0. 一句话架构

WinUI 3 / Vortice DXGI 桌面壳通过 Core 接口驱动 Playback 的 libmpv 客户端，视频经独立渲染线程合成到 SwapChainPanel，设置与历史由 Core 的 JSON 存储持久化。

```
Winna.App（MainWindow / ViewModel / VideoSurface）
  ├─ IPlayerEngine / PlayerState（Winna.Core）
  │    └─ MpvPlayer → LibMpv P/Invoke → libmpv-2.dll
  ├─ VideoSurface（D3D11 device + swap chain + render thread）
  │    └─ MpvPlayer D3D11 render API → back-buffer texture → Present
  └─ AppSettingsStore / HistoryStore（LocalApplicationData）
插件 UI（规划，未接入）
```

架构约束：只有 `Winna.Playback` 能直接调用 libmpv；App 只传 D3D11 COM 指针。视频使用 render API，不使用独立 mpv 窗口或 `--wid`。

## 0.5 任务作用域路由

| 任务类型 | 该读（仅限） | 可忽略 | 入口小节 |
|---|---|---|---|
| 改播放命令 / 轨道 / 状态 | `src/Winna.Core/Playback/`、`src/Winna.Playback/` | XAML、脚本 | §2.1、§3 |
| 改视频渲染 | `Controls/VideoSurface.cs`、`MpvPlayer` 渲染方法、`Native/LibMpvRender.cs` | 设置存储、打包 | §2.2、§7 |
| 改主窗口 / 交互 | `MainWindow.xaml*`、`ViewModels/MainViewModel.cs`、`Styles/IinaTheme.xaml`、`App.xaml` | 原生 P/Invoke | §2.3 |
| 改设置 / 历史 | Core 的 `Settings/`、`HistoryStore`、MainViewModel、对应测试 | 渲染绑定 | §2.4 |
| 改构建 / 依赖 / 发布 | `manager.sh`、`scripts/`、`Directory.*.props`、App csproj | 业务逻辑 | §6 |

## 1. 文件职责速查

| 文件 / 目录 | 职责 | 何时改它 |
|---|---|---|
| `Directory.Build.props` / `Directory.Packages.props` | 版本、TFM、NuGet 单一出处 | 发版、升级依赖 |
| `src/Winna.Core/Playback/` | 播放接口、状态、轨道、历史模型与存储 | 改播放契约、历史规则 |
| `src/Winna.Core/Playback/MediaDirectoryScanner.cs` | 同目录视频扫描、自然排序、本地 / 远程源判定 | 改自动识别同目录视频规则 |
| `src/Winna.Core/Settings/` | 设置模型与原子 JSON 持久化 | 改设置结构 |
| `src/Winna.Playback/MpvPlayer.cs` | 播放命令、轨道、截图、状态轮询、D3D11 render context | 改 libmpv 行为 |
| `src/Winna.Playback/Native/` | libmpv 解析、P/Invoke、渲染参数与内存管理 | 改原生 ABI |
| `src/Winna.App/Controls/VideoSurface.cs` | D3D11 设备、交换链、渲染线程、WARP 回退 | 改视频显示 |
| `src/Winna.App/MainWindow.xaml*` | 悬停显示的标准标题栏覆盖层、自绘窗口命令、全出血视频、底部进度条与播放工具栏、右侧覆盖式图标侧边栏、欢迎页、快捷键、全屏、拖放、按住拖动 | 改窗口交互与 IINA 风格布局 |
| `src/Winna.App/Styles/IinaTheme.xaml` | OSC / 侧边栏按钮、滑块、卡片与半透明按钮样式 | 改控件视觉 |
| `src/Winna.App/App.xaml` | 应用深色主题、面板 / 强调色 / 欢迎页画刷 | 改全局配色 |
| `docs/` | 面向人的技术栈、使用说明与图标说明 | 使用 / 维护方式变化时 |
| `.github/workflows/ci.yml` | CI：setup → verify → package → 上传产物 | 改构建流水线 |
| `dev.bat` / `package.bat` | Windows 资源管理器双击入口，镜像 `manager.sh` | 改开发 / 打包交互 |
| `check-docs.sh` / `.claude/` | 文档机械体检、PostToolUse hook 与显式技能 | 升级模板或改文档流程 |
| `src/Winna.App/ViewModels/` | UI 状态、轨道选择、断点续播、命令、静音与图标状态 | 改交互逻辑 |
| `src/Winna.App/AppLog.cs` | 本地错误与关键生命周期日志 | 改诊断 |
| `src/Winna.App/SingleInstanceCoordinator.cs` | 会话级 Mutex + 命名管道媒体转发 | 改启动 / 单实例 |
| `src/Winna.App/MediaSessionService.cs` | Windows SMTC 元数据、进度与媒体键 | 改系统媒体集成 |
| `src/Winna.App/SubtitleSearchWindow.xaml*` | OpenSubtitles 搜索 / 下载 UI | 改在线字幕体验 |
| `src/Winna.Core/Subtitles/` | OpenSubtitles 客户端、模型、响应与 ZIP 安全解析 | 改在线字幕服务 |
| `src/Winna.Core/Activation/MediaSourceResolver.cs` | `winna://` URL 解析 | 改协议激活 |
| `scripts/RegisterIntegration.ps1` | 当前用户协议 / Open With 注册 | 改系统集成部署 |
| `docs/icons/` | 唯一 SVG 源、PNG/ICO 产物与 `_build.py` | 改产品图标 |
| `src/Winna.Cli/Program.cs` | CLI 参数转发与开发版主程序定位 | 改命令行入口 |
| `src/Winna.Core/CommandLine/` | CLI 参数解析与测试契约 | 改命令行选项 |
| `src/Winna.App/SettingsWindow.xaml*` | 基础播放 / 界面设置窗口 | 改设置 UI |
| `tests/Winna.Core.Tests/` | Core 单元测试 | 新增核心规则 |
| `scripts/` + `manager.sh` | 依赖、构建、运行、打包 | 改工程命令 |

## 2. 按「我要做什么」反查代码位置

### 2.1 播放核心（`Winna.Playback` / `Winna.Core`）

| 我要改的东西 | 关键函数 / 锚点 | 备注 |
|---|---|---|
| 打开 / 暂停 / 停止 | `MpvPlayer.OpenAsync`、`TogglePauseAsync`、`StopAsync` | argv 独立 UTF-8 项 |
| 快进 / 倍速 / 音量 | `SeekByAsync`、`SetPlaybackSpeedAsync`、`SetVolumeAsync` | 有限值检查与范围钳制 |
| 音轨 / 字幕轨 / 章节 | `GetTracksAsync`、`SelectTrackAsync`、`GetChaptersAsync` | track-count / chapter-count 驱动 UI 刷新 |
| 音频滤镜 | `SetAudioFilterAsync`、`AudioFilterPreset` | `af set` / `af clr`，预设来自 Core |
| 截图 | `CaptureScreenshotAsync` | `screenshot-to-file … subtitles` |
| 播放状态字段 | `PlayerState`、`PollPropertiesAsync` | 250ms 轮询，含 speed / track-count |
| 同目录视频识别 | `MediaDirectoryScanner.TryDiscover`、`NaturalStringComparer` | 只扫当前目录一层；按文件名自然排序；排除嵌套目录与非视频 |
| 播完自动连播 | `MainViewModel.AdvanceAfterEndedAsync`、`AutoPlayNext`、`AutoLoadSiblingVideos` | 打开单个本地视频时替换为同目录视频列表；播完推进下一项，不循环 |

### 2.2 视频渲染

| 我要改的东西 | 关键函数 / 锚点 | 备注 |
|---|---|---|
| 创建 / 销毁 render context | `MpvPlayer.AttachD3D11Device`、`DetachD3D11Device` | 必须先于 mpv core 销毁 |
| 渲染一帧 | `MpvPlayer.RenderD3D11Frame`、`VideoSurface.RenderFrame` | 渲染线程只调用 render API |
| D3D11 设备失败 | `VideoSurface.CreateDeviceAndSwapChain` | WARP 回退并禁用硬解 |
| 单帧异常 | `VideoSurface.RenderLoop` | 100ms 后重试，恢复时通知 UI |
| 新渲染 ABI | `Native/LibMpvRender.cs` | 参数以 type=0 结尾 |

### 2.3 主窗口

| 我要改的东西 | 关键函数 / 锚点 | 备注 |
|---|---|---|
| 打开文件 / 启动参数 | `OpenFiles_Click`、`App.OnLaunched` | 多文件替换播放列表 |
| 全屏 / 迷你播放器 | `ToggleFullscreen`、`ToggleMiniPlayer`、`Root_KeyDown` | F11、Ctrl+M，`CompactOverlay` |
| 标准应用标题栏 | `AppTitleBar`、`TitleBarDragRegion`、`ConfigureCustomChrome`、`UpdateTitleBarVisibility` | 40px 覆盖层；品牌块左、媒体文件名居中、自绘命令右；悬停显隐不挤压播放区 |
| 窗口命令 | `Minimize_Click`、`MaximizeRestore_Click`、`CloseWindow_Click`、`UpdateMaximizeRestoreVisual` | 42 / 42 / 46 × 40；深色悬停，关闭红色；最大化图标随 `IsZoomed` 切换 |
| 应用图标菜单 / 最近打开 / 关于 | `AppIconButton`、`ShowAppMenu`、`AppMenuFlyout_Opening`、`RecentMenu`、`About_Click` | 菜单在图标下方左对齐；左键 / 右键 / ArrowDown 打开；最近 10 条 |
| 播放进度条 / 工具栏 | `BottomSeekBar_PointerPressed/Moved/Released`、`UpdateSeekBarPosition`、`OscPanel`、`Root_PointerMoved/Exited` | 进度条常驻；工具栏显示时进度条移到工具栏顶部、工具栏贴底，隐藏时回窗口底部 |
| 工具栏 / 标题栏自动隐藏 | `AutoHidePlaybackBar`、`AutoHideTitleBar`、`UpdatePlaybackBarVisibility`、`UpdateTitleBarVisibility` | 快捷设置 Video 面板勾选；默认勾选（自动隐藏），取消勾选常驻 |
| 右上角工具显隐 | `UpdateTopToolsVisibility`、`UpdateTopToolsFromPointer`、`TopToolsRevealWidth` | 初始隐藏；只在可见区域右侧 100px 出现，移开即淡出 |
| 拖动窗口 | `VideoHost_PointerPressed/Moved`、`TitleBarDragRegion_PointerPressed/Moved`、`CapturePointer`、`SetWindowPos` | 按下即捕获指针；移动超过 4px 后按屏幕坐标移动窗口；欢迎页空白区与标题栏可用 |
| 拖放 | `ContentArea_DragOver/DragLeave/Drop`、`EnableDropTargets`、`DropOverlay` | `Root` 用 `AddHandler(handledEventsToo)` 统一接收；递归给可视树设置 `AllowDrop`，覆盖视频区、欢迎页、侧边栏与标题栏；仅接受 StorageItems，拖入即替换播放列表并播放首个文件 |
| 轨道 / 章节 / 历史面板 | `RefreshTracksAsync`、`RefreshChaptersAsync`、`OpenHistoryItemAsync` | 右侧覆盖式侧边栏中的 Pane |
| 侧边栏开合 / Tab 切换 | `UpdateSidebar`、`SelectSidebarPane`、`OpenSidebar`、`SidebarTab_Click` | 240ms 滑入 / 滑出；顶部固定让出 40px 标题栏 / 命令区 |
| 侧边栏入口 | `TopTools`、`TopPlaylistToggle`、`TopQuickSettingsToggle` | 鼠标靠近右侧 100px 才出现；快捷设置用均衡器图标 |
| 播放控件自动隐藏 | `ShowChrome`、`HideChrome`、`ScheduleChromeHide`、`OscPanel_PointerEntered` | 仅媒体存在时生效；按各自 AutoHide 设置处理工具栏与标题栏 |
| 播放工具栏控件 | `StopCommand`、`PlaylistToggle_Click`、`QuickSettings_Click`、`Mute_Click`、`OpenUrl_Click` | 停止回到欢迎页；侧边栏 / 快捷设置联动；URL 用 ContentDialog |
| 深色标题栏 | `TryEnableDarkTitleBar` | 自定义 chrome 失败回退时仍用 DWM 属性 20/19 |
| 设置窗口 | `Settings_Click`、`SettingsWindow` | 与主 ViewModel 共享设置属性；打开时在主窗口内居中 |

### 2.4 设置与历史

| 我要改的东西 | 关键函数 / 锚点 | 备注 |
|---|---|---|
| 设置持久化 | `AppSettingsStore.Load/Save` | 临时文件原子替换 |
| 记录历史 | `MainViewModel.SavePlaybackCheckpoint` | 切歌 / 停止 / 关闭时记录 |
| 断点续播 | `MainViewModel.ApplyState` | 距首尾 5 秒内不自动续播 |
| 无痕模式 | `MainViewModel.IsIncognito`、`SavePlaybackCheckpoint`、`IncognitoMenuItem` | 会话级；不写历史、不读断点、隐藏最近打开；不持久化该开关 |

## 3. 重点链路

### 打开媒体并显示视频

`OpenFiles_Click` → `MainViewModel.OpenFilesAsync` → `MpvPlayer.OpenAsync` → mpv update callback（仅 `frameSignal.Set`）→ `VideoSurface.RenderLoop` → `MpvPlayer.RenderD3D11Frame` → `IDXGISwapChain1.Present` → `RenderContextReportSwap`。

关键约束：回调中不调用 mpv；普通 mpv API 由 `syncRoot` 串行化，render API 由 `renderSync` 串行化；窗口关闭时先停渲染线程，再 free render context，最后销毁 mpv core。

### 拖放打开媒体

`ContentArea_DragOver`（显示 `DropOverlay`，设置 Copy 与文案）→ `ContentArea_Drop` → `GetStorageItemsAsync` → `MainViewModel.OpenFilesAsync` → `OpenCurrentAsync` → `MpvPlayer.OpenAsync`。

## 4. 数据流 / 接口契约

| 调用方 | 入口 | 关键字段 / 约定 |
|---|---|---|
| App | `OpenAsync(source)` | 本地路径或 mpv URL，空值拒绝 |
| App | `SeekByAsync(offsetSeconds)` | 相对秒数，有限值 |
| App | `SetPlaybackSpeedAsync(speed)` | 0.25–4 倍 |
| App | `SelectTrackAsync(kind, id)` | kind 映射 vid / aid / sid |
| App | `CaptureScreenshotAsync(path)` | PNG 路径，包含字幕 |
| Playback → App | `PlayerState` | 不可变快照；秒、0–100 音量、倍速、轨道数 |
| App → Playback | `AttachD3D11Device(IntPtr)` | 有效 ID3D11Device；WARP 时先 `SetHardwareDecodingEnabled(false)` |

**数据约定**：UI 进度条为 0–1000；历史保留最近 100 项；设置和历史存于当前用户的 `LocalApplicationData/Winna`，不写入仓库。

## 5. 样式 / 资源分段地图

| 区段 | 注释锚点（搜这个） | 内容 |
|---|---|---|
| 全局画刷 | `WindowBackgroundBrush`、`SidebarBackgroundBrush`、`TitleBarBackgroundBrush`、`AccentBrush` | `src/Winna.App/App.xaml`：窗口 / 面板 / 半透明侧边栏 / 标题栏与强调色配色 |
| 控件模板 | `OscButtonStyle`、`OscToggleButtonStyle`、`SidebarTabButtonStyle`、`PaneCardStyle` | `src/Winna.App/Styles/IinaTheme.xaml`：IINA 风格图标按钮、Tab、卡片与滑块样式 |
| 标题栏与窗口命令 | `WindowCommandButtonStyle`、`WindowCloseButtonStyle`、`TitleBarIconButtonStyle` | `Styles/IinaTheme.xaml`：最小化 / 最大化 / 关闭与标题栏图标按钮 |
| 主窗口分区 | `AppTitleBar`、`VideoHost`、`OscPanel`、`BottomSeekBar`、`SidebarHost`、`TopTools` | `src/Winna.App/MainWindow.xaml`：覆盖式标题栏、视频、播放工具栏、进度条、侧边栏与右上角工具 |

## 6. 运维 / 脚本

- `manager.sh`：唯一命令清单；`scripts/winna.ps1`：构建 / 测试 / 发布。
- `dev.bat`：强制关闭仓库内实例并启动独立 `[Dev]` 单实例；失败暂停（`WINNA_NO_PAUSE=1` 可跳过）。
- `package.bat`：快照 → 占用确认（Y 才强制关闭，其它输入取消并返回退出码 2）→ Release 与 Debug 构建 → 事务替换 `dist/release` 与 `dist/dev`；非交互需 `WINNA_FORCE_CLOSE=1`。
- `dist/release/unpack` + `Winna_<version>_x64-unpack.zip` + `SHA256SUMS.txt` + `unpack-manifest.json` 是发布目录约定；`dist/dev/Winna_<version>_x64-unpack-debug.zip` 是 Debug 调试包（保留 PDB）；Release 包排除 PDB。
- WinUI publish 默认可能不复制 `Winna.pri` / `*.xbf`；csproj 的 `CopyWinUIXamlResourcesToPublish` 目标必须保留，否则双击发布版会在 `InitializeComponent` 崩溃。
- 发布时同时 publish `Winna.App` 与 `Winna.Cli` 到同一根目录，CLI 通过同目录 `Winna.exe` 启动主程序。
- 单实例：会话级 Mutex 保证唯一主进程，命名管道 `Winna.Activation.<session>` 只转发媒体路径；第二进程发送后退出。
- `scripts/DownloadLibMpv.ps1`：下载非 v3 x64 `mpv-dev`，支持 `WINNA_7ZIP` 指定便携提取器。
- 原生归档实际文件名为 `libmpv-2.dll`；resolver 同时兼容 `mpv-2.dll` 和 v1 名称。
- 版本与依赖分别集中在 `Directory.Build.props`、`Directory.Packages.props`。

## 7. 易踩的坑 / 设计取舍

- `VideoSurface.Unloaded` 不等于窗口最终关闭，不在其中释放 render context；统一由 `MainWindow.Closed` 驱动释放。
- 单帧渲染异常可能是首帧竞态，渲染线程要重试，不能永久退出；错误提示不能被后续打开操作清除。
- WARP 不支持 D3D11VA；回退时必须 `hwdec=no`，否则可能崩溃。
- 显存耗尽会导致 `D3D11CreateDevice` 返回 `E_OUTOFMEMORY`，甚至 WinUI 在 `InitializeComponent` 抛 `MILERR_NO_HARDWARE_DEVICE`；这是环境资源问题，不能误报为 libmpv 渲染失败。
- libmpv 普通 API 与 render API 使用不同锁；渲染线程不得等待普通 mpv API，避免死锁。
- 单实例管道只接受本会话媒体路径，消息上限 64 KiB；不得扩展为任意命令执行通道。
- 在线字幕 API Key 只从环境变量读取；下载 ZIP 必须限制大小、只取支持扩展名并展平路径，不能写出目标目录。
- SMTC 只镜像播放状态和发送 UI 线程命令；不直接调用 libmpv。
- `sub-auto=fuzzy` 依赖 mpv 的本地字幕模糊匹配；在线字幕仍需独立的服务与额度配置。
- 不用字符串拼接转义媒体路径；所有命令以独立 argv 项传递。
- WinUI `RadioButton` 默认 `MinWidth=120` 会压过样式里的 `Width=38`，图标 Tab 必须显式 `MinWidth=0`；同理注意 ToggleButton / 其他控件的默认最小尺寸。
- Windows 10 的标题栏不跟随 WinUI 深色主题；用 `DwmSetWindowAttribute(hwnd, 20/19, 1)` 开启沉浸式深色，否则会留下亮色非客户区。
- 应用内 `AcrylicBrush` 在部分 Windows 10 / SwapChainPanel 场景会退回不透明 fallback；主窗口侧边栏与 OSC 改用带 alpha 的纯色画刷，保证能透出视频并保持文字可读。
- 侧边栏是覆盖层而非布局列：打开时必须同时给欢迎页、顶部标题、播放栏与进度条设置右侧 inset，否则浮层会压住控件；`SidebarHost` 动画结束后再折叠。
- 主窗口用 `OverlappedPresenter.SetBorderAndTitleBar(true,false)` 移除系统标题栏与命令按钮，再自绘标题栏；每次 `SetPresenter(Overlapped)` 后都要重新调用，否则系统标题栏会回来。API 失败时回退 `ExtendsContentIntoTitleBar` 并隐藏自绘命令。
- 标题栏是覆盖层而非布局行：显隐只切 `Visibility`，不改变 Root 尺寸，否则播放画面会因 SwapChainPanel 重排闪烁。侧边栏固定 `Margin.Top=40` 让出标题栏高度；右上角工具固定在 48px。
- 自绘窗口命令用 `IsZoomed` 判断最大化状态并同步图标与可访问名称；最小化 / 最大化 / 关闭分别走 `OverlappedPresenter` 与 `Close()`。
- 菜单使用 `MenuAnchor` 的附加 Flyout + `AppMenuFlyout.ShowAt(AppTitleBar, FlyoutShowOptions{ Position=(0,32), BottomEdgeAlignedLeft })`；图标按钮在客户区，菜单在图标底部左对齐。
- 窗口拖动不使用 `WM_NCLBUTTONDOWN` / 系统 caption：PointerPressed 时立即捕获指针，移动超过 4px 后按 `GetCursorPos` 屏幕坐标 + `SetWindowPos` 手动移动。内容区 Pointer 事件用 `AddHandler(..., handledEventsToo: true)` 注册；拖动期间停止标题栏 / 工具栏隐藏计时器。判重只排除按钮、列表、滑块等真实交互控件，不能把所有 `Control` 祖先一概排除；`IsInteractiveSource` 沿视觉树向上检查时必须在 `Root` 停止——`Root` 之上还有 WinUI 窗口内部包装的 `ScrollViewer`，继续向上会把所有点击都误判为交互控件。`VideoHost` 必须有 `Background="Transparent"`，否则播放时 `SwapChainPanel` 不参与命中测试，PointerPressed 会绕过它落到 `Root`。
- 底部进度条与控制工具栏是两个独立层：进度条常驻，工具栏只切 Opacity / IsHitTestVisible，不能把进度条一起淡出。`AutoHidePlaybackBar` 关闭时工具栏在媒体存在期间常驻；`AutoHideTitleBar` 关闭时标题栏常驻。
- `ShowChrome` / `HideChrome` 只在 `HasMedia` 时生效，并分别按 AutoHide 设置处理工具栏与标题栏；两者都关闭时不要启动隐藏计时器。取消勾选表示常驻，不是隐藏控件。
- 媒体文件名显示在 `AppTitleBar` 中央的 `TitleBarTitle`，不要在播放区域再放一层标题覆盖层。
- 判断“鼠标移出应用窗口”用 `GetCursorPos` + `GetWindowRect`，而不是仅依赖 XAML PointerExited：移到非客户区域、菜单打开时都不要隐藏。
- 设置窗口打开时按主窗口位置与两者尺寸计算居中位置，再调用 `settingsWindow.AppWindow.Move`。
- 播放工具栏显示时 `BottomSeekBar.Margin.Bottom` 等于 `OscPanel.ActualHeight`（进度条位于栏顶），`OscPanel.Margin.Bottom=0`；工具栏的 `SizeChanged` 要重新计算进度条位置。
- IINA 用于设计 / 行为参考；不暗示官方出品，不复制商标图标。项目及衍生分发遵守 GPLv3。
- 插件运行时尚未实现；未来必须保持权限隔离，Web 内容与核心 JS API 分开建模。
- 无痕模式只影响播放历史 / 断点与最近打开展示：仍会保存音量、倍速等设置；开关本身不写入 `settings.json`，每次启动默认关闭。
- 播完自动连播必须放在 `MainViewModel.ApplyState` 末尾：若提前调用 `OpenCurrentAsync` 会同步改写 `currentSource` / `pendingResumeSource`，导致同一轮状态应用误用旧媒体时长触发断点跳转。
- WinUI 拖放要求指针下的子元素本身 `AllowDrop=true`（不继承父级），否则 `DragOver/Drop` 到不了父容器；主窗口在 `Loaded` 后递归设置整个可视树并在列表项生成时补设，`Root` 用 `AddHandler(..., handledEventsToo: true)` 接收拖放事件。`DragLeave` 在子元素之间移动也会触发，隐藏提示需延迟确认而不是立即隐藏。
- `.vibe-template` 的 `type` 影响 `check-docs.sh`：`desktop-csharp*` / `dotnet*` 才会跳过扫描 `bin/`、`obj/`；本项目使用自定义类型 `desktop-csharp-winui`，不要改回 `docs-only`。
