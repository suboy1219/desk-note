## DeskNote v1.4.2

### Windows

- 修复打字时段落样式刷新可能打断中文输入法候选的问题。颜色与字号在停止输入后更新，候选输入期间暂缓样式、宽度、自动保存和云同步操作。
- 输入法组合输入期间，Esc 留给输入法取消候选；远端下载和同步冲突提示不会打断候选输入。
- 补充输入法事件回归检查，并在发布工作流中执行编辑器与同步回归检查。

### Android

- 提供签名的 Android 1.4.2 APK，包含当前主分支的便签、附件和 WebDAV 同步功能。
- 已在三星真机完成安装与启动验证；协议测试和 Android Lint 通过。联网同步和附件真机流程仍需进一步验证。

### 下载与更新

- Windows x64：推荐 `standalone.zip`（包含运行时）；`framework-dependent.zip` 需要 .NET 10 Desktop Runtime x64。先退出旧程序，再替换文件，现有便签和设置保留。
- Android 8.0 及以上：下载 `DeskNote-v1.4.2-android.apk`。覆盖安装要求签名一致；早期自行构建包如提示签名不兼容，须先同步或导出重要数据，再处理重装。
- `SHA256SUMS.txt` 校验 Windows ZIP；`SHA256SUMS-android.txt` 校验 Android APK。

### 验证

- 13 项编辑器检查（模拟 WPF 输入法事件，不替代实际输入法验收）。
- 10 项桌面同步检查，21 项 Android 协议单元测试。

### English

Defers Windows paragraph formatting until typing pauses and protects IME composition from formatting, saving, synchronization, and Escape handling. Adds editor regression checks to the release workflow. Includes a signed Android 1.4.2 APK verified to install and launch on a Samsung phone. Windows updates preserve notes and settings; Android updates require a matching signing certificate.
