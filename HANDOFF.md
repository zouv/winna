# 接力进度 / Handoff · winna

> 本文件用于 AI 断点续作，只留未完成或待验收事项。新会话先读 `AGENTS.md`，再按 ARCH §0.5 定位代码。维护规则见 AGENTS §5。

## 状态快照

- **最近更新**：2026-12-08
- **整体状态**：🚧 持续开发中；视频、章节、设置、历史、CLI、单实例、SMTC、在线字幕、协议与迷你播放器已落地；插件、OSC、缩略图、安装器仍待实现
- **工作分支**：main
- **最后验证状态**：Release 构建 ✅；43 个 Core 测试 ✅；发布版包含 XBF/PRI 并可直接启动 / 关闭 ✅；`dev.bat` 强关仓库实例并启动 `[Dev]` ✅；`package.bat` 非交互占用保护 ✅；`WINNA_FORCE_CLOSE=1` 打包 ✅；发布目录 / manifest / zip 无 PDB 且 SHA 匹配 ✅；严格文档检查 ✅

## 当前任务（In Progress）

- **目标**：按 ROADMAP 继续补齐未完成内容，不虚报完整移植。
- **范围 / 涉及文件**：P0-2 事件化 / 完整字幕、P0-3 OSC 与缩略图、P1-2 插件、P1-4 安装与更新；按 ARCH §0.5 读取。
- **完成定义**：构建 / 测试 / 真实样本通过，文档同步，不能只靠编译冒充功能完成。

## 进行中（子步骤 / 半成品）

- [x] SMTC 元数据 / 播放控制 / 进度同步与关闭释放。
- [x] OpenSubtitles 客户端、ZIP 安全解压、搜索窗口（需 `WINNA_OPENSUBTITLES_API_KEY`）。
- [x] `winna://` 协议解析与 HKCU 注册 / 卸载脚本。
- [x] 播放列表追加 / 删除、拖放追加、音视频延迟、字幕字号 / 位置、媒体信息面板。
- [x] `dev.bat` / `package.bat` 与 `dist\release\unpack` + zip + manifest + SHA256SUMS 打包规范。
- [x] Winna SVG/PNG/7 帧 ICO 图标，已接入 EXE 嵌入、运行窗口和文件关联。
- [ ] 在线字幕真实 API Key 端到端验证（客户端用模拟 HTTP 测试覆盖）。
- [ ] 设置窗口 / 迷你播放器 / 在线字幕窗口的完整交互截图验收。
- [ ] P0-2：mpv event / observe_property、视频滤镜和更完整字幕行为。
- [ ] P0-3：OSC 布局、缩略图、完整设置页。
- [ ] P1-2：插件宿主与商店；P1-4：安装器、自动更新、签名。

## 待验收（代码已完成，等用户确认）

- **媒体与系统集成第二批**：SMTC、在线字幕、协议注册、延迟、播放列表与 Info 面板。启动和关闭已验证，部分新窗口需交互桌面截图确认。

## 阻塞 / 待决策（Blockers）

- 当前桌面会话的鼠标 / 屏幕捕获可能不可用；窗口回归需结合进程状态、日志与无窗口 harness，不能以黑截图判定。
- 在线字幕需要真实 OpenSubtitles API Key 才能做网络端到端验证；不得把密钥写入仓库、日志或设置。
- Windows App SDK 1.7 与当前 .NET SDK PRI 不兼容，保持 1.8。

## 下一步（Next Steps）

1. 交互桌面可用时验证：Tracks 在线字幕窗口、SMTC 媒体浮层、Settings 字幕样式、播放列表 Add/Remove、Ctrl+M、F11、关闭。
2. P0-2：把属性轮询迁移到 `observe_property`，补充视频滤镜与字幕样式边界。
3. P0-3：设计并实现 OSC 自动隐藏与缩略图预览；再按 ADR 引入插件宿主。
4. 收尾时运行 `sh manager.sh verify` 和 `sh manager.sh package`。

## 本任务验证（Verify）

- 43 个 Core 测试覆盖时间 / 媒体信息格式化、标题、章节、设置、历史、CLI、协议解析、OpenSubtitles 响应和 ZIP 路径安全。
- `dev.bat`：仓库内实例强关、独立 `[Dev]` 单实例、构建启动与失败暂停路径已实测成功路径；`package.bat`：非交互拒绝强杀、环境变量确认、事务发布已实测。
- 发布目录 `dist\release\unpack` + `Winna_0.1.1_x64-unpack.zip` + `SHA256SUMS.txt`；zip 包含 XBF/PRI/图标，无 PDB，manifest 版本 0.1.1；SHA256 匹配。
- 已修复 publish 遗漏 `Winna.pri` / `*.xbf` 导致发布版双击崩溃；发布版实测启动、响应、正常关闭。
- 图标：`docs/icons/winna.svg` 生成 8 个 PNG 与 7 帧 ICO；EXE 嵌入图标可提取，运行窗口大/小图标句柄非零。
- 章节 / 音频滤镜 / D3D11 WARP harness 通过；SMTC 启停无异常日志。

## 本任务决策（Decisions）

- 在线字幕只从环境变量取 API Key；下载限制 25 MiB、单字幕 10 MiB、只接受字幕扩展名并展平 ZIP 路径。
- 文件关联只写 HKCU 的 OpenWithProgids，不修改受保护的 Windows UserChoice 默认关联。
- SMTC 只发命令回 UI 线程，不直接操作 libmpv。
- `dev.bat` / `package.bat` 只强制关闭 `ExecutablePath` 位于本仓库内的 `Winna.exe`；安装在其他位置的实例不受影响。`dev` 使用 `WINNA_INSTANCE_SUFFIX=dev` 独立单实例。
- 打包使用 `.runtime/staging/package/release`，成功后隔离并替换 `dist/release`；失败保留旧发布目录。非 TTY 下拒绝交互强杀，可用 `WINNA_FORCE_CLOSE=1` 显式确认。

## 待解问题 / 给用户的提问（Open Questions）

无；继续按 ROADMAP 优先级推进。
