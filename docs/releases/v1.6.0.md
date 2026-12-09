## DeskNote v1.6.0

### 剪贴板历史

- 窗口顶部新增「便签 / 剪贴板」切换。DeskNote 运行期间会自动记录从任意程序复制的文本、图片和文件列表。
- 剪贴板记录支持搜索、点「复制」或双击复制回系统剪贴板，也可右键删除单条记录。
- 点「清空」立即清空全部记录；历史还会在每天 23:00 自动清空，若当时程序未运行，下次启动会补清过期记录。
- 剪贴板历史保存在本机，不上传 WebDAV。文本和文件路径写入 `clipboard-history.json`，图片以 PNG 保存在 `clipboard-images\`。

### 贴图

- 贴图窗口新增置顶守护，在截图、菜单和对话框操作后仍能恢复并保持置顶。
- 打开贴图右键菜单、保存对话框或提示框时会暂时暂停置顶守护，避免浮窗遮挡操作。

### 下载与更新

- Windows x64：推荐 `standalone.zip`（包含运行时）；`framework-dependent.zip` 需要 .NET 10 Desktop Runtime x64。先退出旧程序，再替换文件，现有便签和设置保留。
- `SHA256SUMS.txt` 校验 Windows ZIP。
- 本次发布仅提供 Windows 构建，不包含 Android 与 HarmonyOS 安装包；已有安装和数据不受影响。

### 验证

- 49 项编辑器、截图与剪贴板回归检查。
- 10 项桌面同步检查。
- Windows Release 构建、两种 Windows x64 包打包与 GitHub Release 发布通过。

### English

DeskNote v1.6.0 adds clipboard history. Switch between the **便签 / 剪贴板** tabs at the top of the window. While DeskNote is running, it records text, images, and file lists copied from any app. Search the history, click **复制** or double-click an entry to copy it back, or right-click to delete one item. **清空** clears everything immediately, and the history also clears automatically every day at 23:00; if DeskNote was not running at that time, stale records are removed on the next launch.

Clipboard history stays on this computer and is not uploaded to WebDAV. Text and file paths are stored in `clipboard-history.json`, and images are saved as PNG files under `clipboard-images\`. This release also adds a topmost guard for pinned images so they return to the front after screenshots, menus, and dialogs.

This release provides Windows x64 packages only; Android and HarmonyOS packages are not included. Windows updates preserve notes and settings.
