## DeskNote v1.7.0

### 开机自启动

- 在「设置 → 启动」中勾选「开机自启动」并保存，即可在登录 Windows 后后台运行；默认关闭，无需管理员权限。
- 取消勾选并保存即可关闭；移动程序后重新勾选并保存，可更新启动路径。
- 读取 Windows 中的实际启动项状态；保存失败时会提示错误，不保存本次设置。

### 单实例与窗口唤回

- 同一 Windows 会话中，不同目录和版本的 DeskNote 共用单实例锁。
- 再次打开程序会唤回已有窗口；重复以 `--startup` / `--silent` 启动时保持静默。
- 启动期间收到的唤回请求会保留，程序异常退出后可重新启动。

### 设置窗口

- 设置窗口支持调整大小，内容超出时可滚动，底部操作按钮和提示始终可见。
- 适配高 DPI、小屏幕与多显示器工作区，文本可换行，窗口不会超出当前屏幕工作区。

### 下载与更新

- Windows x64：推荐 `DeskNote-v1.7.0-win-x64-standalone.zip`（包含运行时）；`DeskNote-v1.7.0-win-x64-framework-dependent.zip` 需要 .NET 10 Desktop Runtime x64。
- 先退出旧程序，再替换文件，现有便签和设置保留。`SHA256SUMS.txt` 用于校验 Windows ZIP。
- 若此前在 `shell:startup` 中手动创建过快捷方式，请删除旧快捷方式以免重复启动。
- 本次发布仅提供 Windows 构建，不包含 Android 与 HarmonyOS 安装包。

### 验证

- 编辑器、截图、剪贴板、启动项读写和设置窗口回归检查通过，覆盖 100%、150%、200%、300% 缩放。
- 15 项桌面同步回归检查通过。
- 单实例跨进程唤回、正常退出后重启和异常退出恢复检查通过。

### English

DeskNote v1.7.0 adds an optional start-at-sign-in switch in Settings. It registers the current executable for the current Windows user and starts hidden, without requiring administrator access. Disable it by unchecking the option and saving. If you move the executable, save the enabled option again to update its path.

Launching DeskNote again now brings the existing window to the foreground. Copies in different folders and versions share the same instance lock within a Windows session. Repeated `--startup` / `--silent` launches remain silent, activation requests during startup are retained, and the app can restart after a crash.

The settings window is resizable and scrollable, with persistent action buttons and validation messages. It adapts to high DPI, smaller screens, and multiple monitors. Regression checks cover 100%, 150%, 200%, and 300% scaling, startup registration, single-instance behavior, and desktop sync.

This release provides Windows x64 packages only. Exit the old app before replacing its files; notes and settings are preserved. If you previously created a shortcut in `shell:startup`, remove it to avoid duplicate launches.
