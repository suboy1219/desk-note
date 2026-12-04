# DeskNote Android

原生 Android 客户端，应用名称「便签」，包名 `com.suboy.desknote`。支持 Android 8.0（API 26）及以上；同一个 APK 可用于 ARM 和 x86 手机／平板，无需 .NET 运行时。

## 使用

- 编辑后约 0.6 秒自动保存，切换应用时也会保存。每个非空行使用交替底色。
- 「附件」使用系统文件选择器导入图片或文件，单文件不超过 100 MB。点击附件可打开、改名或移除记录。
- 「云设置」填写与 Windows 版相同的 WebDAV `note.txt` 完整地址、账号和应用密码，即可同步文字和附件。
- 「同步」手动同步。可选自动同步在启动和保存后触发，不提供常驻后台同步。
- 双端修改会显示本地／远端预览，选择保留本地或使用远端；取消会保留本地。上传使用 ETag 条件请求，服务器未提供强 ETag 时拒绝覆盖现有便签。
- 「更多 → 导出便签」保存纯文本 `note.txt`，包含附件引用但不打包附件文件。接收远端版本前保留应用私有目录内的 `note.before-sync.txt` 恢复副本。

数据存储在 Android 应用私有目录，WebDAV 密码使用 Android Keystore AES-GCM 加密。应用不请求全部文件访问权限，不包含分析统计或广告。公网只允许 HTTPS，HTTP 仅支持显式的局域网／回环地址并在设置时提示。跨地址重定向不携带凭据继续访问，请填写服务器最终文件地址。

Android 版没有 Windows 的全局快捷键、托盘和后台置顶行为。移除附件会同步删除引用，但当前不自动清理服务器上不再引用的附件文件；避免误删其他设备仍在使用的文件。卸载应用会删除未同步的本地数据，请先同步或导出。

## 构建可安装 APK

需要 JDK 17、Android SDK Platform 36、Android Build Tools 36，以及 PowerShell 7。设置 `JAVA_HOME`、`ANDROID_HOME` 后，在仓库根目录运行：

```powershell
pwsh -File android/build-apk.ps1
```

脚本运行 Release 构建、Android Lint、协议单元测试，签名并校验 APK，输出：

```text
dist/android/DeskNote-v1.4.2-android.apk
dist/android/SHA256SUMS.txt
```

首次构建会创建本机 Release 签名，私钥保存在 `%LOCALAPPDATA%\DeskNote\android-signing\release.p12`，随机密码使用当前 Windows 用户的 DPAPI 保护，保存在同目录 `password.xml`。这些文件不会写入 Git 或 APK。后续构建复用同一签名，可覆盖安装保留数据；需要备份该私钥和密码才能在其他机器继续发布兼容更新，`password.xml` 只能由原 Windows 用户解密。没有发布至应用商店。

也可使用 Android Studio 打开此目录。`gradlew.bat assembleDebug` 生成使用 Android 调试证书的开发包；不要混用两种签名覆盖安装。

## 验证

```powershell
cd android
.\gradlew.bat :app:testReleaseUnitTest :app:lintRelease
adb install -r ..\dist\android\DeskNote-v1.4.2-android.apk
```

测试覆盖桌面附件标记互通、同步方向判断、首传、ETag 冲突防护、并发冲突再次检查、重定向凭据保护、WebDAV 目录创建、附件哈希校验及大小限制。1.4.1 已在 Android 16（API 36）模拟器上复现并修复 1.4.0 的启动空指针异常，验证了 Release APK 正常启动，以及编辑自动保存、云设置、暗色主题重启和 Keystore 密码加解密。尚未在三星真机上验证；系统文件选择器、不同字体大小和键盘行为仍需在具体设备上检查。

### 启动回归测试

`StartupSmokeTest` 使用真实 Android 窗口生命周期，验证窗口挂载、密码框遮蔽、编辑自动保存、云设置、暗色重启和 Keystore；要求全新隔离模拟器，拒绝在真机上运行。测试会重置模拟器内此应用的便签和设置，不要对真实数据执行。应用／测试 APK 使用相同的调试签名，测试包只用于验证，不是交付给用户的 Release 包。

```powershell
cd android
.\gradlew.bat :app:assembleDebug :app:assembleDebugAndroidTest
# 安装到已启动、没有用户数据的隔离模拟器；设备上的同名应用须使用调试签名。
adb -s emulator-5554 install -r app/build/outputs/apk/debug/app-debug.apk
adb -s emulator-5554 install -r app/build/outputs/apk/androidTest/debug/app-debug-androidTest.apk
adb -s emulator-5554 shell am instrument -w -e isolatedEmulator true com.suboy.desknote.test/com.suboy.desknote.StartupSmokeTest
```

通过时输出 `PASS: launch, attached window, masked password field, edit, autosave, cloud settings, dark restart, Keystore`。该测试检查 UI 真正就绪后的状态栏控制器初始化，覆盖 1.4.0 因为在 `setContentView` 前调用 `PhoneWindow.getInsetsController` 而启动崩溃的回归。