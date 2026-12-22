# 接力进度 / Handoff · winna

> 本文件用于 AI 断点续作，只留未完成或待验收事项。新会话先读 `AGENTS.md`，再按 ARCH §0.5 定位代码；维护规则见 AGENTS §5，信息去向见 AGENTS §5.0。

## 状态快照

- **最近更新**：2026-12-22
- **整体状态**：✅ 无进行中任务；0.2.0 主窗口 / 标题栏交互等待用户验收
- **工作分支**：main
- **最后验证状态**：`sh manager.sh verify` ✅（Release 43 个测试通过、Release 构建 0 警告、严格文档检查通过）；`sh manager.sh package` ✅（`dist/dev/Winna_0.2.0_x64-unpack-debug.zip` 与 `dist/release/` unpack、zip、`SHA256SUMS.txt` 已生成，SHA256SUMS 含 Release / Debug 两项哈希）；`init.sh --upgrade` 已将机械文件更新到模板 2026-11-19.1

## 当前任务（In Progress）

- 无。

## 进行中（子步骤 / 半成品）

- （无。）

## 待验收（代码已完成，等用户确认）

- **标准标题栏 / 播放栏改造**：验收看点——标题栏以覆盖层悬停显示，显隐时播放区域不缩放、不闪动；左侧应用图标 + Winna + v0.2.0，整条标题栏中间显示播放中的文件名，菜单从图标下方左对齐弹出，“最近打开”二级菜单，另有“关于…”对话框显示版本 + @zouv；右侧自绘最小化 / 最大化 / 关闭常态清晰、深色悬停、关闭红色悬停；快捷设置中 Auto-hide 两个开关默认勾选，取消勾选后工具栏 / 标题栏常驻；工具栏显示时进度条位于工具栏顶部、工具栏贴住窗口底边，隐藏时进度条回到窗口底部；工具栏含停止按钮，停止后回欢迎页；右上角工具只在右侧 100px 内出现；视频区与欢迎页空白区域按住左键移动即拖动窗口，标题栏同样可拖；拖入新媒体立即替换播放列表；应用菜单设置窗口在主窗口内居中。
- **IINA 风格主窗口**：验收看点——全出血视频；右侧半透明图标侧边栏可滑入 / 滑出并在打开时让出播放栏与欢迎页；右上角常驻侧边栏 / 快捷设置入口；六个 Tab 可切换；齿轮打开快捷设置；静音与 Open URL 可用。
- **媒体与系统集成第二批**：SMTC、在线字幕、协议注册、延迟、播放列表与 Info 面板；部分新窗口需在交互桌面截图确认。
- **模板对齐与打包脚本修正**：验收看点——`sh manager.sh package` 产出 `dist/dev/Winna_<version>_x64-unpack-debug.zip` 与 `dist/release/` 下 unpack、zip、`SHA256SUMS.txt`，`SHA256SUMS.txt` 同时含 Release / Debug zip 哈希；`package.bat` 交互确认时只有输入 Y 才强制关闭，其它输入取消并返回退出码 2；`dev.bat` / `package.bat` 失败或取消时暂停，`WINNA_NO_PAUSE=1` 可跳过；`.vibe-template` 类型为 `desktop-csharp-winui`；`sh check-docs.sh --strict` 通过。

## 阻塞 / 待决策（Blockers）

- 在线字幕真实 OpenSubtitles API Key 端到端验证需要用户本机密钥，不得写入仓库、日志或设置。
- Windows App SDK 1.7 与当前 .NET SDK PRI 不兼容，保持 1.8。
- 真实桌面交互验收尚未完成；需用户实际点击 / 拖动确认标题栏、工具栏、菜单、拖放、设置窗口居中与打包脚本交互（2026-12-22 检查 LogonUI 未运行，桌面已可交互）。

## 下一步（Next Steps）

1. 用户按「待验收」实测 0.2.0 标题栏 / 播放栏 / 侧边栏 / 拖动 / 拖放、设置窗口居中与打包脚本；发现问题时只改 `MainWindow.xaml*`、`Styles/IinaTheme.xaml`、对应 ViewModel 或 `scripts/winna.ps1` 并同步文档。
2. P0-2：把属性轮询迁移到 `observe_property`，补充视频滤镜与字幕样式边界。
3. P0-3：缩略图预览、播放栏位置自定义与完整设置页。
4. P1-2：插件宿主与商店；P1-4：安装器、自动更新、签名。
5. 收尾时运行 `sh manager.sh verify`、`sh check-docs.sh --strict` 和 `sh manager.sh package`。

## 本任务验证（Verify）

- （无进行中任务；通用命令见 AGENTS §4。）

## 本任务决策（Decisions）

- （无。）

## 待解问题 / 给用户的提问（Open Questions）

- 无；继续按 ROADMAP 优先级推进。
