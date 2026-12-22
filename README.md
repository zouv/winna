# Winna

<p align="center">
  <img src="docs/icons/winna-128.png" width="112" height="112" alt="Winna icon">
</p>

> 源码仓库：<https://github.com/zouv/winna>

一款基于 **libmpv** 的现代 Windows 媒体播放器，UI、功能与交互设计以 [IINA](https://github.com/iina/iina) 为参考。Winna 是独立的 Windows 实现，不是 IINA 官方版本。

## 当前状态

已交付 **0.2.0 开发版**：

- IINA 风格主窗口与标准标题栏覆盖层：全出血视频、自动隐藏播放工具栏、右侧半透明图标侧边栏、欢迎页、标题栏居中媒体文件名、自绘窗口命令、最近打开 / 关于菜单和 Auto-hide 开关。
- WinUI 3 深色主窗口、D3D11 + SwapChainPanel 原生视频渲染与 WARP 回退。
- 文件多选、启动参数、拖放、播放列表、全屏及常用键盘控制。
- 播放 / 暂停、停止、列表切换、相对快进快退、倍速和音量调节。
- 音轨 / 字幕轨选择、外挂字幕、带字幕截图、本地字幕自动匹配。
- 内置音频滤镜预设（响度标准化、低音增强、人声增强）。
- 设置窗口、章节导航、最近播放历史、断点续播和紧凑置顶迷你播放器。
- 音频 / 字幕延迟、字幕字号与位置、媒体信息面板。
- SMTC 系统媒体控制、OpenSubtitles 在线字幕、`winna://` 协议和用户级文件关联脚本。
- CLI 启动器、单实例管道转发、libmpv 动态加载、渲染线程重试、错误日志、CI、Core 单元测试和发布脚本。

**已知边界**：插件系统、完整 OSC 布局、缩略图、安装器与自动更新尚未实现；在线字幕需要本机 API Key；设置窗口和迷你播放器的完整交互验收仍需在可交互桌面补测。完整计划见 [`ROADMAP.md`](ROADMAP.md)。

## 环境与快速开始

- Windows 10 1809+ x64
- .NET SDK 10.0.402 或兼容的更新功能版本
- Git Bash、Windows PowerShell 5.1+
- 自动下载 libmpv 时需要 7-Zip；可用 `WINNA_7ZIP` 指定便携提取器，也可手动提供 DLL

```bash
sh manager.sh setup
sh manager.sh dev
```

不安装 libmpv 也能编译和启动界面，但播放引擎会提示不可用。也可以直接启动媒体：

```bash
src/Winna.Cli/bin/Debug/net10.0/win-x64/winna-cli.exe "C:\path\to\video.mkv"
```

已有 Winna 窗口时，新启动会经本机会话命名管道把媒体转发给已有实例。详见 [`docs/02-使用说明.md`](docs/02-使用说明.md)。

## manager.sh 命令一览

所有命令都通过 `sh manager.sh <命令>` 执行（Windows 用 Git Bash），与 `sh manager.sh help` 一致。

| 命令 | 说明 |
|---|---|
| `setup` | Restore .NET dependencies and download libmpv (requires 7-Zip) |
| `doctor` | Check .NET, PowerShell, and libmpv availability |
| `dev` | Build Debug and start Winna |
| `run` | Start the existing Debug build |
| `build` | Build the solution in Debug configuration |
| `test` | Run all unit tests |
| `verify` | Run Release tests, build, and strict documentation checks |
| `package` | Publish a self-contained x64 release zip |
| `clean` | Remove build and packaging output |
| `check-docs` | Check AI collaboration documentation |
| `help` | Show this command list |

## 双击脚本（Windows）

根目录的 `.bat` 是给资源管理器双击用的入口，逻辑与 `manager.sh` 同源：

| 脚本 | 作用 |
|---|---|
| `dev.bat` | 强制关闭仅位于本仓库内的运行实例，构建 Debug 并启动 `Winna [Dev]`；失败时暂停窗口（`WINNA_NO_PAUSE=1` 可跳过） |
| `package.bat` | 快照现有产物、检查占用并交互确认、构建 Release 与 Debug 包，收集到 `dist\release\` 与 `dist\dev\`；取消返回退出码 2，失败或取消时暂停（`WINNA_NO_PAUSE=1` 可跳过） |

`package.bat` 交互确认强制关闭时只有输入 Y 才继续，其它输入取消并保留运行中的实例；非交互环境遇到占用进程时会拒绝继续，确认可强制关闭时设置 `WINNA_FORCE_CLOSE=1`。

发布目录规范：

```text
dist\dev\Winna_<version>_x64-unpack-debug.zip   Debug 调试包（顶层为同名目录，保留 PDB）
dist\release\unpack\                 Release 免安装目录（含 README.txt、unpack-manifest.json）
dist\release\Winna_<version>_x64-unpack.zip
dist\release\SHA256SUMS.txt          hash *filename（含 Release 与 Debug zip）
```

`dev` 实例使用独立的窗口标题和单实例标识，不关闭或干扰安装在其他位置的 Winna。

## 目录结构

```text
src/Winna.App/           WinUI 3 窗口、ViewModel 与视频表面
src/Winna.Core/          播放接口、设置、历史、CLI 解析和可测试通用逻辑
src/Winna.Playback/      libmpv 封装与播放引擎
src/Winna.Cli/           命令行启动器与单实例转发
tests/                   Core 单元测试
scripts/                 构建、运行、依赖下载与发布脚本
deps/libmpv/             本机原生依赖（DLL 不入库）
docs/                    面向人的技术栈与使用文档
AGENTS.md                AI 工作规则
ARCHITECTURE.md          面向 AI 的代码链路图谱
ROADMAP.md               总体开发计划与完成度
HANDOFF.md               跨会话交接状态
CHANGELOG.md             面向使用者的版本变化
```

> AI 协作说明：项目基于 `vibe-coding-starter` 初始化。AI 代理开工先读 [`AGENTS.md`](AGENTS.md) 和 [`HANDOFF.md`](HANDOFF.md)。

## 许可与致谢

项目采用 [GPLv3](LICENSE)。第三方组件和 IINA 参考关系见 [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md)。
