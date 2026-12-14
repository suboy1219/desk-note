# DeskNote · 便签

**DeskNote is a Windows desktop sticky notes and clipboard history utility with global hotkeys, automatic saving, screenshots, attachments and optional WebDAV sync.**

**项目介绍 / Project website:** [简体中文](https://suboy1219.github.io/suboy/tools/desk-note/) · [English](https://suboy1219.github.io/suboy/en/tools/desk-note/)


**简体中文** | [English](README.en.md)

一个安静的 Windows 桌面便签。按 `Alt+F3`（可更换）随时呼出，写下灵感，切回工作；内容自动保存。

[下载最新版本](https://github.com/suboy1219/desk-note/releases/latest) · [所有版本](https://github.com/suboy1219/desk-note/releases)

![DeskNote 当前亮色与暗色界面示意：彩色条目、剪贴板 tab 与底部工具栏](docs/images/themes.png)

*按当前窗口布局绘制的界面示意，展示彩色条目、剪贴板入口与底部工具栏；使用公开示例文字，不是实机截图。应用界面目前为中文，支持输入中英文。*

## 功能

- **随叫随到**：全局快捷键呼出 / 收起，呼出时置顶并聚焦；默认 `Alt+F3`，可在右下角「设置」中更换。
- **专注工作**：点击其他软件后取消置顶、沉到底层；平时不显示任务栏按钮。
- **系统托盘**：点击托盘图标呼出便签；右键可显示、隐藏或退出程序。
- **剪贴板历史**：窗口顶部可切换「便签 / 剪贴板」tab。DeskNote 运行期间会自动记录从任意程序复制的文本、图片和文件列表，最多保留最近 100 条；相同内容不会重复记录，再次复制会移到最前并更新时间。可搜索、点「复制」或双击记录复制回系统剪贴板，也可右键删除单条。点「清空」立即清空，历史还会在每天晚上 23:00 自动清空；若当时程序未运行，下次启动会补清过期记录。
- **截图与贴图**：按 `F1` 或点右下角「截图」框选屏幕区域，可用「方框」「直线」在截图上标注，再复制、保存为 PNG、贴成置顶浮窗，或作为附件直接加入便签；按 `F3` 把剪贴板图片贴到鼠标附近。贴图支持拖动、缩放、复制、另存和关闭。右下角「设置」中可以调整截图 / 贴图快捷键、默认保存位置，以及截图期间是否暂时隐藏便签；右键「截图」按钮或托盘菜单也可快速更换快捷键。
- **自动保存**：停止输入约 0.6 秒后保存，失焦或退出时也会保存。
- **图片 / 文件附件**：点右下角「附件」选择图片或任意文件；也可以直接按 `Ctrl+V`，把剪贴板里的截图或图片加入便签。每个附件显示回形针图标和文件名，点击后用系统默认程序打开。右键图标可编辑名称、替换文件或删除。附件会随 WebDAV 自动上传和下载，单文件上限 100 MB。
- **可选 WebDAV 云同步**：把 `note.txt` 和附件同步到坚果云、Nextcloud、群晖等兼容服务；启动时、从后台回到前台和保存后自动同步，也可 `Ctrl+Shift+S` 手动同步，冲突时选择保留本地或远端。
- **亮色 / 暗色**：`Ctrl+T` 或右下角按钮切换，记住主题偏好。
- **轻巧编辑**：多行纯文本、Tab、不自动换行（超长行可横向滚动），窗口可拉伸，最小 300 × 220。
- **每条一种底色**：相邻条目用 6 种低饱和底色轮换，亮色 / 暗色各一套色调，易区分又不刺眼；条目之间留有空隙，文字深浅与字号也会随条目轻微变化。回车后每个非空行都是独立条目，链接和列表项也不会并入上一条。
- **单实例**：同一登录会话内只运行一个便签，不同目录或版本也不能多开；重复手动启动会唤回已有窗口，`--startup` / `--silent` 重复启动保持静默。
- **可选开机自启**：在设置中开启「开机自启动」，登录 Windows 后在后台运行，等待快捷键呼出。

## 下载与运行

在 [Releases](https://github.com/suboy1219/desk-note/releases/latest) 选择 **Windows x64** 压缩包，解压到固定目录后双击 `DeskNote.exe`。

| 文件 | 适合谁 | 运行要求 |
| --- | --- | --- |
| `DeskNote-v1.7.0-win-x64-standalone.zip` | 推荐，大多数用户 | 已包含 .NET 运行时 |
| `DeskNote-v1.7.0-win-x64-framework-dependent.zip` | 已安装 .NET 的用户 | .NET 10 Desktop Runtime x64 |
| `SHA256SUMS.txt` | 校验下载文件 | 比对 SHA-256 哈希值 |

支持 Windows 10 / 11 x64，无需安装器。完整包首次运行时会将内嵌本机库解压到临时目录。精简包请安装 [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/10.0)。

> 平时不在任务栏显示，收起后可点击系统托盘图标或用当前快捷键唤回（默认 `Alt+F3`）。若快捷键被其他软件占用，应用会提示并退回任务栏显示，托盘图标仍可使用。

## Android

Android 客户端源码位于 [`android/`](android/README.md)，支持 Android 8.0 及以上的便签自动保存、附件和 WebDAV 同步。运行 `pwsh -File android/build-apk.ps1` 可生成签名 APK，输出到 `dist/android/`。手机与电脑使用同一个 WebDAV `note.txt` 地址即可同步。

## 鸿蒙原生版

ArkTS / ArkUI 客户端源码位于 [`harmony/`](harmony/README.md)，面向 HarmonyOS API 23 及以上，提供自动保存、附件、亮暗主题和 WebDAV 同步。运行 `pwsh -File harmony/build-hap.ps1 -Install` 可构建签名 HAP 并安装到已授权的 USB 设备，输出到 `dist/harmony/`。调试签名的 HAP 受设备授权约束，不是应用市场发行包；详情及当前功能范围见鸿蒙版说明。

## 快捷键

| 快捷键 | 操作 |
| --- | --- |
| `Alt+F3`（默认，可更换） | 全局呼出 / 收起 |
| `F1`（默认，可更换） | 区域截图 |
| `F3`（默认，可更换） | 贴图剪贴板图片 |
| `Ctrl+Enter` | 截图选区加入便签（截图过程中） |
| `Ctrl+Z` | 撤销截图上的标注（截图过程中） |
| `Ctrl+V` | 粘贴文本；剪贴板为图片时加入便签 |
| `Esc` | 取消截图 / 关闭当前贴图 / 隐藏窗口 |
| `Ctrl+S` | 立即保存 |
| `Ctrl+Shift+S` | 立即同步（需先配置 WebDAV） |
| `Ctrl+T` | 切换亮色 / 暗色 |
| `Alt+F4` 或右上角 `X` | 退出程序 |

点击右下角「设置」按钮，在「快捷键」中直接按下新的组合键（需包含 `Ctrl` 或 `Alt`，`Shift` 可搭配使用），再点「保存」即可生效并自动记住；「恢复默认」可还原为 `Alt+F3`。

截图快捷键默认为 `F1` 和 `F3`，与 Snipaste 的操作习惯接近；可在「设置」→「截屏」中修改，也可以右键右下角「截图」按钮或使用托盘中的「截图快捷键…」快速调整。截图快捷键支持 `F1`–`F24` 单键，或包含 `Ctrl` / `Alt` 的组合键。框选后单击选区外，会自动复制截图并关闭截屏；也可以按 `Ctrl+Enter` 加入便签、`Enter` 贴图、`Ctrl+C` 复制、`Ctrl+S` 保存，或拖动选区边缘调整大小。点工具栏「方框」或「直线」后，在选区内拖动即可标注，按 `Ctrl+Z` 撤销上一条标注，再次点击工具或按 `Esc` 退出标注。复制截图后，在便签中按 `Ctrl+V` 也能把图片作为附件插入。

## 云同步（可选）

首次点击右下角「云同步」会打开设置；配置完成后，左键立即同步，右键可再次打开设置。也可以右键托盘图标选择「云同步设置…」。填写 WebDAV 文件地址、用户名和应用密码即可，支持坚果云、Nextcloud、群晖等兼容 WebDAV 的服务。

1. 远端地址填写完整文件路径，例如 `https://dav.jianguoyun.com/dav/DeskNote/note.txt`；地址以 `/` 结尾时会自动补上 `note.txt`。
2. 用户名和密码使用服务商提供的 WebDAV 账号或应用密码。DeskNote 目前使用 Basic 认证。
3. 可以先点「测试连接」确认地址和凭据，再保存。

同步行为：

- 启动时、从后台回到前台和保存后自动同步；关闭自动同步后，可用 `Ctrl+Shift+S`、右键托盘「立即同步」或右键「云同步」按钮手动同步。
- 首次同步时，如果本地和远端都有不同内容，会提示选择保留本地还是使用远端。
- 后续同步按上次同步状态判断；两边都改过时会弹出对比窗口，不会静默覆盖。
- 远端保存一个 UTF-8 纯文本 `note.txt`（上限 2 MB），以及同目录下的 `attachments/` 附件目录；附件单文件上限 100 MB。
- 每一行 `note.txt` 仍是一条记录，附件条目以专用标记保存在同一文件中；附件文件按内容哈希存放，同步时校验并自动补齐缺失副本。
- 右键图标可以编辑名称、替换文件或删除；删除会立即清理本机缓存，并在便签成功同步后清理云端旧文件。若云端清理失败，会保留待清理记录并在下次同步重试。
- 每次成功同步后会自动扫描本机与远端的 `attachments` 目录，删除不再被 `note.txt` 引用的旧附件和空哈希目录，旧版本遗留的孤儿附件也会被回收。最近 10 分钟内创建的文件、仍被引用的文件，以及包含未知内容的目录会保留；清理前会再次核对远端便签，其他设备刚修改时暂缓到下次同步。
- 密码使用 Windows DPAPI 加密，只能由当前 Windows 用户解密；换电脑或换用户后需要重新输入。
- 公网地址必须使用 HTTPS；本机或局域网 HTTP 地址会显示安全提示。

## 开机自启（可选）

打开「设置 → 启动」，勾选「开机自启动」并点击「保存」。默认关闭；取消勾选并保存即可关闭，无需管理员权限。

启用后会在当前用户的 Windows 启动项中登记 `DeskNote.exe --startup`。登录后在后台运行，按当前快捷键（默认 `Alt+F3`）呼出。不带参数手动启动时直接显示窗口，`--silent` 与 `--startup` 等效。移动程序目录后，重新勾选并保存即可更新启动路径。

如果以前手动在 `shell:startup` 文件夹创建过启动快捷方式，请先删除旧快捷方式，避免重复启动；设置开关只管理本程序创建的启动项。

## 数据与备份

| 文件 | 位置 |
| --- | --- |
| 便签内容（UTF-8 纯文本） | `%APPDATA%\DeskNote\note.txt` |
| 附件文件 | `%APPDATA%\DeskNote\attachments\` |
| 剪贴板历史索引（UTF-8 JSON） | `%APPDATA%\DeskNote\clipboard-history.json` |
| 剪贴板图片 | `%APPDATA%\DeskNote\clipboard-images\` |
| 主题、快捷键、截图与 WebDAV 配置 | `%APPDATA%\DeskNote\settings.json` |

退出程序后同时复制 `note.txt` 和 `attachments` 文件夹即可完整备份或还原；只复制 `note.txt` 会保留附件图标，但不会包含附件文件本体。更新时替换程序文件即可，数据保存在独立目录。删除 `settings.json` 可恢复默认亮色主题与 `Alt+F3`、`F1`、`F3` 快捷键，同时清除 WebDAV 配置；WebDAV 密码不会以明文写入该文件。

剪贴板历史独立于便签，不上传 WebDAV。历史文本和文件路径以本机明文保存在 `clipboard-history.json`，图片以 PNG 保存；相同内容会自动去重，最多保留最近 100 条，每天 23:00 还会自动删除这些记录和对应图片。

## 从源码构建

需要 Windows 和 .NET 10 SDK。

```powershell
git clone https://github.com/suboy1219/desk-note.git
cd desk-note
dotnet build DeskNote.csproj -c Release
```

同步回归检查（使用本机模拟 WebDAV，不连接真实账号）：

```powershell
dotnet run --project tests/SyncTests/SyncTests.csproj -c Release
```

编辑器、截图与剪贴板回归检查（使用临时数据目录和模拟输入法事件，不改动个人便签）：

```powershell
dotnet run --project tests/EditorTests/EditorTests.csproj -c Release
```

完整包（包含运行时）：

```powershell
dotnet publish DeskNote.csproj -c Release -r win-x64 -p:SelfContained=true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false --artifacts-path dist/build/standalone -o dist/standalone
```

精简包（依赖已安装的 .NET 10 Desktop Runtime）：

```powershell
dotnet publish DeskNote.csproj -c Release -r win-x64 -p:SelfContained=false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false --artifacts-path dist/build/framework-dependent -o dist/framework-dependent
```

推送 `v*.*.*` 版本标签后，[发布工作流](.github/workflows/release.yml) 会构建两个包、生成 SHA-256 校验文件，并创建 GitHub Release。

## 源码结构

| 文件 | 作用 |
| --- | --- |
| `Program.cs` | 程序入口、单实例与启动参数 |
| `NoteForm.cs` | 编辑、自动保存、主题与窗口行为 |
| `ClipboardHistory.cs` | 剪贴板历史模型、本地持久化、100 条上限与每日 23:00 清理边界 |
| `ClipboardHistoryView.cs` | 剪贴板 tab 的搜索、记录列表与复制 / 删除界面 |
| `HotkeyDialog.cs` | 更换全局快捷键的对话框与按键校验 |
| `SettingsDialog.cs` | 统一设置面板：开机自启动、快捷键、截屏行为与保存位置 |
| `StartupRegistration.cs` | 当前用户的 Windows 开机自启动项管理 |
| `ScreenCaptureOverlay.cs` | 多显示器截图蒙层、区域选择与截图工具栏 |
| `PinnedImageForm.cs` | 可拖动、缩放的置顶贴图窗口 |
| `SnipHotkeyDialog.cs` | 截图与贴图快捷键设置 |
| `SnipHotkeyRules.cs` | 截图快捷键校验规则 |
| `SnipService.cs` | 屏幕捕获、裁剪、PNG 保存与剪贴板处理 |
| `Interop.cs` | Win32 热键、窗口层级与主题接口 |
| `WebDavClient.cs` | WebDAV 下载、上传、目录创建与错误映射 |
| `WebDavSyncService.cs` | 同步判断、冲突处理与本地同步状态 |
| `WebDavSettingsDialog.cs` | WebDAV 配置与连接测试界面 |
| `SyncConflictDialog.cs` | 本地 / 远端内容对比与冲突选择 |
| `SecretProtector.cs` | 使用 Windows DPAPI 加密 WebDAV 密码 |
| `AttachmentRef.cs` | 附件标记、文件名处理和附件路径 |
| `AttachmentStore.cs` | 附件导入、内容哈希与本地缓存 |
| `AttachmentEditDialog.cs` | 附件重命名、替换与文件选择器 |
| `app.ico` | 应用图标 |

## 已知限制

- 便签正文仍是纯文本；附件以独立图标条目显示，不提供图片预览、富文本或多页。
- Windows 桌面版支持 Windows 10 / 11 x64；Android 客户端支持 Android 8.0 及以上，鸿蒙原生版面向 HarmonyOS API 23 及以上，详见 [Android 说明](android/README.md) 和 [鸿蒙版说明](harmony/README.md)。移动端不提供桌面全局快捷键、系统托盘或常驻后台同步，目前没有 iOS 或网页版本。
- 云同步仅支持 WebDAV Basic 认证和 `note.txt` 加附件目录，不提供多设备实时协作或历史版本。
- 截图标注目前支持方框和直线，暂不提供自由涂鸦、滚动长截图、OCR 或历史记录；贴图是临时浮窗，退出 DeskNote 后会关闭。
- 剪贴板历史仅在 DeskNote 运行期间实时捕获；若 23:00 未运行，过期记录会在下次启动时补清。当前不提供暂停捕获、收藏或加密，历史文本和文件路径以本机明文保存。
- 默认快捷键 `Alt+F3` 若被其他软件占用，可点击右下角「设置」换一个组合。
- 文档提供中英文版本，应用自身的按钮与提示目前为中文。

## 检测更新

右键系统托盘图标，选择 **帮助 → 检测更新**。程序会比较当前版本和本项目 GitHub 最新正式发布版；发现新版后可选择打开发布页下载。无正式发布版或网络失败时会显示提示。
