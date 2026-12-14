# DeskNote

**Project website:** [English](https://suboy1219.github.io/suboy/en/tools/desk-note/) · [简体中文](https://suboy1219.github.io/suboy/tools/desk-note/)

[简体中文](README.md) | **English**

A quiet Windows desktop notepad. Press `Alt+F3` (customizable), capture a thought, and get back to work. Your notes save automatically.

[Download the latest release](https://github.com/suboy1219/desk-note/releases/latest) · [All releases](https://github.com/suboy1219/desk-note/releases)

![Illustration of DeskNote's current light and dark themes, with colored entries, the clipboard tab, and the footer toolbar](docs/images/themes.png)

*UI illustration of the current window layout, showing colored entries, the clipboard tab, and the footer toolbar. It uses public sample text and is not a live screenshot. The app currently has a Chinese interface and accepts both Chinese and English text.*

## Features

- **Always within reach**: a global shortcut shows or hides the note, brought to the front and focused. The default is `Alt+F3`; change it in **设置** at the bottom right.
- **Stay focused**: switching to another app removes the always-on-top state and moves the note behind other windows. No taskbar button during normal use.
- **System tray**: click the tray icon to show the note, or right-click to show, hide, or exit the app.
- **Clipboard history**: switch between the **便签 / 剪贴板** tabs at the top of the window. While DeskNote is running, it records text, images, and file lists copied from any app and keeps the most recent 100 entries. Duplicate content is not added again; copying it moves the existing entry to the front and refreshes its time. Search the history, click **复制** or double-click an entry to copy it back, or right-click to delete one item. **清空** clears everything immediately, and the history also clears automatically every day at 23:00; if DeskNote was not running at that time, stale records are removed on the next launch.
- **Screenshots and pinned images**: press `F1` or click **截图** at the bottom right to select a screen region, annotate it with rectangles and lines, then copy it, save it as PNG, pin it as an always-on-top image, or add it directly to the note as an attachment. Press `F3` to pin an image from the clipboard near the pointer. Pins can be moved, resized, copied, saved, or closed. **设置** lets you change the capture / pin shortcuts, the default save folder, and whether the note hides during capture; right-click **截图** or use the tray menu for quick shortcut changes.
- **Automatic saving**: saves about 0.6 seconds after typing stops, and on focus loss or exit.
- **Image and file attachments**: click **附件** at the bottom right to choose an image or any file, or press `Ctrl+V` to add a screenshot / image from the clipboard. Each attachment shows a paperclip icon and its filename and opens in the system default app. Right-click the icon to rename it, replace the file, or delete it. Attachments upload and download with WebDAV automatically, up to 100 MB per file.
- **Optional WebDAV sync**: sync `note.txt` and attachments to Jianguoyun, Nextcloud, Synology, and other WebDAV services. It syncs on launch and after saves, supports `Ctrl+Shift+S` for manual sync, and shows a side-by-side conflict prompt.
- **Light and dark themes**: use `Ctrl+T` or the bottom-right button; your preference is remembered.
- **Simple editing**: multiline plain text, tabs, no auto-wrap (long lines scroll horizontally), and a resizable window, with a minimum size of 300 × 220.
- **One tint per entry**: adjacent entries cycle through six low-saturation background tints, with a separate set for light and dark themes. Entries are separated by a little space, and text tone and size shift subtly from entry to entry. Each nonempty line is a separate entry, including links and list items.
- **Single instance**: only one note runs per Windows session, including copies in different folders or versions. Launching again brings back the existing window; repeated `--startup` / `--silent` launches stay silent.
- **Optional startup launch**: `--startup` starts hidden at sign-in, ready for the global shortcut.

## Download and run

Choose a **Windows x64** ZIP from [Releases](https://github.com/suboy1219/desk-note/releases/latest), extract it to a permanent folder, and run `DeskNote.exe`.

| File | Best for | Requirements |
| --- | --- | --- |
| `DeskNote-v1.7.0-win-x64-standalone.zip` | Recommended for most users | Includes the .NET runtime |
| `DeskNote-v1.7.0-win-x64-framework-dependent.zip` | Users who already have .NET | .NET 10 Desktop Runtime x64 |
| `SHA256SUMS.txt` | Verifying downloads | Compare SHA-256 file hashes |

Supports Windows 10 / 11 x64; no installer is needed. The standalone build extracts its bundled native libraries to a temporary directory on first launch. The smaller build requires [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/10.0).

> There is normally no taskbar button. Click the system tray icon or use your current shortcut (default `Alt+F3`) to bring the note back after hiding it. If another app has claimed the shortcut, DeskNote shows a warning and falls back to a taskbar button; the tray icon remains available.

## Android

The native Android client lives in [`android/`](android/README.md). It supports autosave, attachments, and WebDAV sync on Android 8.0 and later. Run `pwsh -File android/build-apk.ps1` to build a signed APK; the output goes to `dist/android/`. Phones and PCs can sync through the same WebDAV `note.txt` URL.

## HarmonyOS

The ArkTS / ArkUI client lives in [`harmony/`](harmony/README.md) and targets HarmonyOS API 23 and later. It provides autosave, attachments, light and dark themes, and WebDAV sync. Run `pwsh -File harmony/build-hap.ps1 -Install` to build a signed HAP and install it on an authorized USB device; the output goes to `dist/harmony/`. A debug-signed HAP is tied to authorized devices and is not a store-ready package. See the HarmonyOS README for the current feature scope.

## Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| `Alt+F3` (default, customizable) | Show / hide from any app |
| `F1` (default, customizable) | Capture a screen region |
| `F3` (default, customizable) | Pin an image from the clipboard |
| `Ctrl+Enter` | Add the captured region to the note (while capturing) |
| `Ctrl+Z` | Undo the last annotation (while capturing) |
| `Ctrl+V` | Paste text; add a clipboard image as an attachment |
| `Esc` | Cancel capture / close the active pin / hide the window |
| `Ctrl+S` | Save immediately |
| `Ctrl+Shift+S` | Sync now (after WebDAV setup) |
| `Ctrl+T` | Toggle light / dark theme |
| `Alt+F4` or the top-right `X` | Exit |

Click **设置** at the bottom right, then press a new combination in the **快捷键** section (it must include `Ctrl` or `Alt`; `Shift` is optional). Click **保存** to apply and remember it; **恢复默认** restores `Alt+F3`.

Capture shortcuts default to `F1` and `F3`, matching the familiar Snipaste workflow. Change them in **设置** → **截屏**, or right-click **截图** / choose **截图快捷键…** from the tray menu for quick access. A single `F1`–`F24` key is supported, as is a combination containing `Ctrl` or `Alt`. After selecting a region, click outside the selection to copy it and close the capture overlay automatically. You can also press `Ctrl+Enter` to add it to the note, `Enter` to pin, `Ctrl+C` to copy, or `Ctrl+S` to save; drag the selection edges to resize it. Click **方框** (rectangle) or **直线** (line) in the toolbar, then drag inside the selection to annotate; press `Ctrl+Z` to undo the last annotation, and click the tool again or press `Esc` to leave annotation mode. After copying a screenshot, press `Ctrl+V` in the note to insert it as an attachment.

## WebDAV sync (optional)

The first click on **云同步** at the bottom right opens setup; after configuration, left-click syncs immediately and right-click opens setup again. You can also right-click the tray icon and choose **云同步设置…**. Enter the WebDAV file URL, username, and app password. Jianguoyun, Nextcloud, Synology, and other WebDAV-compatible services are supported.

1. Use the full file URL, for example `https://dav.jianguoyun.com/dav/DeskNote/note.txt`. If the URL ends with `/`, `note.txt` is appended automatically.
2. Use the WebDAV account or app password from your provider. DeskNote currently uses Basic authentication.
3. Use **Test connection** before saving.

Behavior:

- Syncs on launch, when returning to the foreground, and after saves. With automatic sync off, use `Ctrl+Shift+S`, **立即同步** in the tray menu, or right-click the **云同步** button.
- On the first sync, if local and remote both contain different content, you choose which side to keep.
- Later syncs compare against the last sync state. If both sides changed, a side-by-side dialog prevents silent overwrites.
- The remote side stores a UTF-8 plain-text `note.txt` (2 MB limit) and an `attachments/` directory next to it. Each attachment is limited to 100 MB.
- Each line of `note.txt` is still one entry; attachment entries use a dedicated marker in the same file. Attachment bodies are content-addressed, verified during sync, and missing copies are downloaded automatically.
- Right-click an icon to rename, replace, or delete it. Deletion removes the local cache immediately and removes the old remote file after the note syncs successfully. Failed cloud cleanup is queued and retried on the next sync.
- Every successful sync scans the local and remote `attachments` directories and removes files no longer referenced by `note.txt`, along with empty hash folders; orphans left by older versions are reclaimed too. Files created in the last 10 minutes, referenced files, and directories containing unknown content are retained. Cleanup rechecks the remote note and pauses until the next sync if another device has changed it.
- The password is encrypted with Windows DPAPI and can only be decrypted by the current Windows user. Re-enter it after moving to another PC or Windows user.
- Public addresses must use HTTPS. HTTP for localhost or a LAN address shows a security warning.

## Start at sign-in (optional)

In **Settings → 启动 (Startup)**, check **开机自启动 (Start at sign-in)** and click **Save**. It is off by default. Uncheck it and save to disable it; administrator access is not required.

This registers `DeskNote.exe --startup` in the current user's Windows startup entries. The app starts hidden at sign-in; press your current shortcut (default `Alt+F3`) to show it. Starting without arguments shows the window immediately. `--silent` is an alias for `--startup`. After moving the app, check the option and save again to refresh its path.

If you previously added a shortcut manually in `shell:startup`, delete that shortcut to avoid duplicate launches. The setting manages only the startup entry created by DeskNote.

## Data and backups

| File | Location |
| --- | --- |
| Note contents (UTF-8 plain text) | `%APPDATA%\DeskNote\note.txt` |
| Attachment files | `%APPDATA%\DeskNote\attachments\` |
| Clipboard history index (UTF-8 JSON) | `%APPDATA%\DeskNote\clipboard-history.json` |
| Clipboard images | `%APPDATA%\DeskNote\clipboard-images\` |
| Theme, shortcut, screenshot, and WebDAV settings | `%APPDATA%\DeskNote\settings.json` |

Exit the app before copying or restoring both `note.txt` and the `attachments` folder for a complete backup. Copying only `note.txt` keeps attachment icons but not the attachment files. To update, replace the program files; your note is stored separately. Delete `settings.json` to restore the default light theme, the `Alt+F3`, `F1`, and `F3` shortcuts, and to clear WebDAV settings. The WebDAV password is never stored in plaintext in that file.

Clipboard history is separate from the note and is never uploaded through WebDAV. History text and file paths are stored locally in plain text in `clipboard-history.json`, and images are stored as PNG files. Duplicate content is removed automatically, only the most recent 100 entries are kept, and all of these records and images are deleted automatically every day at 23:00.

## Build from source

Requires Windows and the .NET 10 SDK.

```powershell
git clone https://github.com/suboy1219/desk-note.git
cd desk-note
dotnet build DeskNote.csproj -c Release
```

Run sync regression checks against a local mock WebDAV server:

```powershell
dotnet run --project tests/SyncTests/SyncTests.csproj -c Release
```

Run editor, screenshot, and clipboard regression checks with temporary data and simulated IME events:

```powershell
dotnet run --project tests/EditorTests/EditorTests.csproj -c Release
```

Standalone build, including the runtime:

```powershell
dotnet publish DeskNote.csproj -c Release -r win-x64 -p:SelfContained=true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false --artifacts-path dist/build/standalone -o dist/standalone
```

Smaller build, requiring an installed .NET 10 Desktop Runtime:

```powershell
dotnet publish DeskNote.csproj -c Release -r win-x64 -p:SelfContained=false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false --artifacts-path dist/build/framework-dependent -o dist/framework-dependent
```

Pushing a `v*.*.*` version tag triggers the [release workflow](.github/workflows/release.yml), which builds both packages, generates SHA-256 checksums, and creates a GitHub Release.

## Source layout

| File | Purpose |
| --- | --- |
| `Program.cs` | Entry point, single-instance handling, and launch arguments |
| `NoteForm.cs` | Editing, automatic saving, themes, and window behavior |
| `ClipboardHistory.cs` | Clipboard history model, local persistence, 100-entry limit, and the daily 23:00 cutoff |
| `ClipboardHistoryView.cs` | Clipboard tab search, entry list, and copy / delete UI |
| `HotkeyDialog.cs` | Shortcut-change dialog and key validation |
| `SettingsDialog.cs` | Unified settings for startup, shortcuts, capture behavior, and save location |
| `StartupRegistration.cs` | Windows startup entry management for the current user |
| `ScreenCaptureOverlay.cs` | Multi-monitor capture overlay, region selection, and toolbar |
| `PinnedImageForm.cs` | Resizable always-on-top image pin window |
| `SnipHotkeyDialog.cs` | Capture and pin shortcut settings |
| `SnipHotkeyRules.cs` | Capture shortcut validation rules |
| `SnipService.cs` | Screen capture, cropping, PNG saving, and clipboard handling |
| `Interop.cs` | Win32 hotkeys, window ordering, and theme APIs |
| `WebDavClient.cs` | WebDAV download, upload, directory creation, and error mapping |
| `WebDavSyncService.cs` | Sync decisions, conflict handling, and local sync state |
| `WebDavSettingsDialog.cs` | WebDAV setup and connection test UI |
| `SyncConflictDialog.cs` | Local / remote comparison and conflict choice |
| `SecretProtector.cs` | Windows DPAPI protection for the WebDAV password |
| `AttachmentRef.cs` | Attachment markers, filename handling, and paths |
| `AttachmentStore.cs` | Attachment import, content hashing, and local cache |
| `AttachmentEditDialog.cs` | Attachment rename/replace UI and file picker |
| `app.ico` | Application icon |

## Limitations

- The note body is plain text; attachments are separate icon entries, without image previews, rich text, or multiple pages.
- The desktop app supports Windows 10 / 11 x64. The native Android client in [`android/`](android/README.md) supports Android 8.0+, and the ArkTS / ArkUI client in [`harmony/`](harmony/README.md) targets HarmonyOS API 23+. Both provide autosave, attachments, and compatible WebDAV sync, but not the Windows global hotkey, tray, or persistent background sync. There is no iOS or web client.
- WebDAV sync supports Basic authentication and `note.txt` plus an attachment directory; it does not provide real-time multi-device collaboration or history.
- Screenshot annotation supports rectangles and lines only; freehand drawing, scrolling capture, OCR, and history are not yet available. Pins are temporary floating windows and close when DeskNote exits.
- Clipboard history is captured live only while DeskNote is running. If the app is not running at 23:00, stale records are cleared on the next launch. There is currently no pause, pin, or encryption option, and history text and file paths are stored locally in plain text.
- If another app uses the default `Alt+F3`, click **设置** at the bottom right to choose another combination.
- Documentation is available in Chinese and English; the app's buttons and messages are currently in Chinese.

## Check for updates

Right-click the system tray icon and choose **Help → Check for updates** (帮助 → 检测更新). The app compares its version with the latest stable GitHub release and offers to open the release page when an update is available. It also reports missing releases and connection errors.
