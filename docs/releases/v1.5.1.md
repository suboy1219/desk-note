## DeskNote v1.5.1

### 截图标注

- 截图工具栏新增「方框」「直线」，可在选区内直接标注。
- 按 `Ctrl+Z` 撤销上一条标注；再次点击当前工具或按 `Esc` 退出标注模式。
- 标注会一并写入复制、保存、贴图和加入便签的截图结果。

### 更快复制

- 框选后单击选区外，会自动复制截图并关闭截屏，不再需要点「复制」。
- 在选区外拖动仍会开始新的框选，方便重新选择区域。
- `Esc`、右键和「取消」仍保持取消截图的原有行为。

### 下载与更新

- Windows x64：推荐 `standalone.zip`（包含运行时）；`framework-dependent.zip` 需要 .NET 10 Desktop Runtime x64。先退出旧程序，再替换文件，现有便签和设置保留。
- `SHA256SUMS.txt` 校验 Windows ZIP。
- 本次发布仅提供 Windows 构建，不包含 Android 与 HarmonyOS 安装包；已有安装和数据不受影响。

### 验证

- 37 项编辑器与截图回归检查。
- 10 项桌面同步检查。
- Windows Release 构建、两种 Windows x64 包打包与 GitHub Release 发布通过。

### English

DeskNote v1.5.1 makes screenshot annotation and copying faster. Use the new **方框** (rectangle) and **直线** (line) tools to mark a selection; press `Ctrl+Z` to undo the latest annotation, and annotations are included when you copy, save, pin, or attach the screenshot.

After selecting a region, a single click outside the selection now copies it and closes the overlay, so there is no need to click **复制**. Dragging outside the selection still starts a new selection, and `Esc`, right-click, and **取消** continue to discard the capture.

This release provides Windows x64 packages only; Android and HarmonyOS packages are not included. Windows updates preserve notes and settings.
