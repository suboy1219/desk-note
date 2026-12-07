## DeskNote v1.4.3

### Windows

- 统一编辑区与附件菜单的右键菜单样式，跟随亮色、暗色主题及主题切换。
- 完善悬停、禁用状态、分隔线、圆角和阴影细节，菜单层次更清晰。

### Android

- 改进附件文本的触控命中范围，减少点击附件无响应的问题。
- 本次发布仅提供 Windows 构建，不包含 Android 安装包。

### 下载与更新

- Windows x64：推荐 `standalone.zip`（包含运行时）；`framework-dependent.zip` 需要 .NET 10 Desktop Runtime x64。先退出旧程序，再替换文件，现有便签和设置保留。
- `SHA256SUMS.txt` 校验 Windows ZIP。
- 本次未包含 Android 与 HarmonyOS 安装包；已有安装和数据不受影响。

### 验证

- 13 项编辑器检查（模拟 WPF 输入法事件，不替代实际输入法验收）。
- 10 项桌面同步检查。
- Windows Release 构建通过。
- Android 源码 Release 编译与 21 项协议测试通过，Lint 无错误。

### English

Unifies light and dark theme styling for the editor and attachment context menus, including hover, disabled, separator, corner radius, and shadow details. Improves Android attachment touch hit-testing in the source tree. Android source compilation, lint, and 21 protocol tests pass. This release provides Windows x64 packages only; Android and HarmonyOS packages are not included. Windows updates preserve notes and settings.
