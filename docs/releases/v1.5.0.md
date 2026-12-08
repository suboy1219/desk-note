## DeskNote v1.5.0

### 截图与贴图

- 新增区域截图：按 `F1` 或点击右下角「截图」，在任意屏幕区域框选后可复制、保存为 PNG、贴成置顶浮窗，或直接作为附件加入便签。
- 截图支持多显示器与跨屏选区，可拖动边缘调整范围；框选后按 `Ctrl+C` 复制、`Ctrl+S` 保存、`Ctrl+Enter` 加入便签、`Enter` 贴图。
- 新增剪贴板贴图：按 `F3` 将图片贴到鼠标附近。贴图窗口支持拖动、缩放、复制、另存和关闭，并在 DeskNote 退出时自动关闭。
- 在便签中按 `Ctrl+V` 可直接把剪贴板图片作为附件插入，保留截图名称并随 WebDAV 同步。

### 设置与操作

- 新增统一「设置」面板，可配置全局呼出、区域截图、剪贴板贴图快捷键，截图保存目录，以及截图期间是否暂时隐藏便签。
- 截图和贴图快捷键支持 `F1`–`F24` 单键或包含 `Ctrl` / `Alt` 的组合键；右键「截图」按钮或使用托盘菜单可快速调整。
- 截图结束后恢复此前窗口与前台状态；查找高亮等编辑状态在窗口失焦后仍可正常显示。

### 编辑与稳定性

- 修复删除附件后撤销可能引发的序列化崩溃。
- 输入时不再频繁重建段落样式或改变文档宽度，减少长行编辑中的横向跳动，并保持滚动位置与光标可见。

### 下载与更新

- Windows x64：推荐 `standalone.zip`（包含运行时）；`framework-dependent.zip` 需要 .NET 10 Desktop Runtime x64。先退出旧程序，再替换文件，现有便签和设置保留。
- `SHA256SUMS.txt` 校验 Windows ZIP。
- 本次发布仅提供 Windows 构建，不包含 Android 与 HarmonyOS 安装包；已有安装和数据不受影响。

### 验证

- 30 项编辑器与截图回归检查。
- 10 项桌面同步检查。
- Windows Release 构建、两种 Windows x64 包打包与 GitHub Release 发布通过。

### English

DeskNote v1.5.0 adds region capture and pinned images. Press `F1` or click **截图** to select any screen region, then copy it, save it as PNG, pin it on top, or add it to the note as an attachment. Press `F3` to pin a clipboard image near the pointer, and press `Ctrl+V` in the note to insert clipboard images as attachments. Pinned images can be moved, resized, copied, saved, and closed.

A new **设置** panel configures the show / capture / pin shortcuts, screenshot save directory, and whether the note hides during capture. Screenshot and pin shortcuts accept a single `F1`–`F24` key or a combination containing `Ctrl` or `Alt`. This release also fixes a crash when undoing after attachment deletion and reduces document width and scroll jumps while typing.

This release provides Windows x64 packages only; Android and HarmonyOS packages are not included. Windows updates preserve notes and settings.
