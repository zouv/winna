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
插件 UI / 在线字幕 / CLI IPC（规划，未接入）
```

架构约束：只有 `Winna.Playback` 能直接调用 libmpv；App 只传 D3D11 COM 指针。视频使用 render API，不使用独立 mpv 窗口或 `--wid`。

## 0.5 任务作用域路由

| 任务类型 | 该读（仅限） | 可忽略 | 入口小节 |
|---|---|---|---|
| 改播放命令 / 轨道 / 状态 | `src/Winna.Core/Playback/`、`src/Winna.Playback/` | XAML、脚本 | §2.1、§3 |
| 改视频渲染 | `Controls/VideoSurface.cs`、`MpvPlayer` 渲染方法、`Native/LibMpvRender.cs` | 设置存储、打包 | §2.2、§7 |
| 改主窗口 / 交互 | `MainWindow.xaml*`、`ViewModels/MainViewModel.cs` | 原生 P/Invoke | §2.3 |
| 改设置 / 历史 | Core 的 `Settings/`、`HistoryStore`、MainViewModel、对应测试 | 渲染绑定 | §2.4 |
| 改构建 / 依赖 / 发布 | `manager.sh`、`scripts/`、`Directory.*.props`、App csproj | 业务逻辑 | §6 |

## 1. 文件职责速查

| 文件 / 目录 | 职责 | 何时改它 |
|---|---|---|
| `Directory.Build.props` / `Directory.Packages.props` | 版本、TFM、NuGet 单一出处 | 发版、升级依赖 |
| `src/Winna.Core/Playback/` | 播放接口、状态、轨道、历史模型与存储 | 改播放契约、历史规则 |
| `src/Winna.Core/Settings/` | 设置模型与原子 JSON 持久化 | 改设置结构 |
| `src/Winna.Playback/MpvPlayer.cs` | 播放命令、轨道、截图、状态轮询、D3D11 render context | 改 libmpv 行为 |
| `src/Winna.Playback/Native/` | libmpv 解析、P/Invoke、渲染参数与内存管理 | 改原生 ABI |
| `src/Winna.App/Controls/VideoSurface.cs` | D3D11 设备、交换链、渲染线程、WARP 回退 | 改视频显示 |
| `src/Winna.App/MainWindow.xaml*` | 主窗口、Playlist / History / Tracks、快捷键、全屏、拖放 | 改窗口交互 |
| `src/Winna.App/ViewModels/` | UI 状态、轨道选择、断点续播、命令 | 改交互逻辑 |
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
| 拖放 | `ContentArea_DragOver`、`ContentArea_Drop` | 仅接受 StorageItems |
| 轨道 / 章节 / 历史面板 | `RefreshTracksAsync`、`RefreshChaptersAsync`、`OpenHistoryItemAsync` | Pivot 在 MainWindow.xaml |
| 设置窗口 | `Settings_Click`、`SettingsWindow` | 与主 ViewModel 共享设置属性 |

### 2.4 设置与历史

| 我要改的东西 | 关键函数 / 锚点 | 备注 |
|---|---|---|
| 设置持久化 | `AppSettingsStore.Load/Save` | 临时文件原子替换 |
| 记录历史 | `MainViewModel.SavePlaybackCheckpoint` | 切歌 / 停止 / 关闭时记录 |
| 断点续播 | `MainViewModel.ApplyState` | 距首尾 5 秒内不自动续播 |

## 3. 重点链路

### 打开媒体并显示视频

`OpenFiles_Click` → `MainViewModel.OpenFilesAsync` → `MpvPlayer.OpenAsync` → mpv update callback（仅 `frameSignal.Set`）→ `VideoSurface.RenderLoop` → `MpvPlayer.RenderD3D11Frame` → `IDXGISwapChain1.Present` → `RenderContextReportSwap`。

关键约束：回调中不调用 mpv；普通 mpv API 由 `syncRoot` 串行化，render API 由 `renderSync` 串行化；窗口关闭时先停渲染线程，再 free render context，最后销毁 mpv core。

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

## 6. 运维 / 脚本

- `manager.sh`：唯一命令清单；`scripts/winna.ps1`：构建 / 测试 / 发布。
- `dev.bat`：强制关闭仓库内实例并启动独立 `[Dev]` 单实例；失败暂停。
- `package.bat`：快照 → 占用确认 → Release 构建 → 事务替换 `dist/release`；非交互需 `WINNA_FORCE_CLOSE=1`。
- `dist/release/unpack` + `Winna_<version>_x64-unpack.zip` + `SHA256SUMS.txt` + `unpack-manifest.json` 是发布目录约定；Release 排除 PDB。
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
- IINA 用于设计 / 行为参考；不暗示官方出品，不复制商标图标。项目及衍生分发遵守 GPLv3。
- 插件运行时尚未实现；未来必须保持权限隔离，Web 内容与核心 JS API 分开建模。
