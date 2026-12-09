## DeskNote v1.6.1

### 剪贴板历史

- 最多保留最近 100 条；超过上限时自动移除最旧记录及对应图片。
- 文本、图片和文件列表内容相同时不再重复记录，再次复制会把已有记录移到最前并更新时间。
- 启动时会自动合并旧版本历史中已有的重复项。

### 云同步与附件

- 开启自动同步时，从后台返回 DeskNote 会触发一次同步。
- 每次成功同步后会清理本机和 WebDAV 上不再被 `note.txt` 引用的旧附件与空哈希目录。
- 最近 10 分钟内创建的文件、仍被引用的文件以及包含未知内容的目录会保留；清理前会再次核对远端便签，避免与其他设备的并发修改冲突。

### 下载与更新

- Windows x64：推荐 `DeskNote-v1.6.1-win-x64-standalone.zip`（包含运行时）；`DeskNote-v1.6.1-win-x64-framework-dependent.zip` 需要 .NET 10 Desktop Runtime x64。先退出旧程序，再替换文件，现有便签和设置保留。
- `SHA256SUMS.txt` 校验 Windows ZIP。
- 本次发布仅提供 Windows 构建，不包含 Android 与 HarmonyOS 安装包；已有安装和数据不受影响。

### 验证

- 63 项编辑器、截图与剪贴板回归检查。
- 15 项桌面同步检查。
- Windows Release 构建、两种 Windows x64 包打包与 GitHub Release 发布通过。

### English

DeskNote v1.6.1 improves clipboard history and sync cleanup. Clipboard history now keeps the most recent 100 entries and deduplicates identical text, images, and file lists; existing duplicates are merged on startup, and copying an item again moves it to the front.

Automatic sync now runs when DeskNote returns to the foreground. After a successful sync, unreferenced local and remote attachment files and empty hash folders are removed, with a 10-minute grace period. Referenced files, recent files, and directories containing unknown content are retained, and cleanup rechecks the remote note to avoid racing another device.

This release provides Windows x64 packages only; Android and HarmonyOS packages are not included. Windows updates preserve notes and settings.
