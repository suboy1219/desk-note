# DeskNote 鸿蒙原生版

ArkTS / ArkUI 原生客户端，应用名称「便签」，Bundle ID `com.suboy.desknote`，版本 1.4.3。面向 HarmonyOS API 23 及以上，支持手机、平板和 2in1，不依赖 Android 兼容环境。

支持纯文本编辑、停止输入 600 ms 后自动保存、进入后台保存、亮暗主题、附件导入／打开／导出／移除记录、导出便签，以及 WebDAV 手动／启动、回到前台与保存后自动同步。密码保存在鸿蒙 Asset Store 中，禁止凭据云同步；配置文件只保存凭据别名。便签保存在应用私有目录的 `note.txt`，通过临时文件、fsync 和重命名提交。

与 Windows、Android 共用 UTF-8 `note.txt` 及附件标记协议；在「云设置」填写相同的 WebDAV 文件完整地址、用户名和应用密码即可同步。便签上限 2 MB，单个附件上限 100 MB，附件下载校验长度与 SHA-256。同步使用 ETag 条件更新；首次两边都有内容或双方均修改时显示冲突预览，再次确认远端版本后才应用选择。下载替换本地便签前保留 `note.before-sync.txt`。HTTP 仅允许显式局域网／回环地址，网络层关闭重定向，避免凭据跨地址发送。

此首版将附件显示在独立列表，编辑正文时将附件记录整理到文末。暂不提供逐行彩色背景、附件改名或删除云端遗留附件；移除记录不会删除服务器上的附件文件。导出的 `note.txt` 包含附件引用，不打包附件文件。卸载前请同步或导出本地数据。

## 构建和安装

本机需要 Node.js、DevEco Studio（SDK 含 API 23 的 HTTP `customMethod` / `maxRedirects` 支持）以及 DevEco CLI。默认本机工具位置为 `D:\tools\DevEcoStudio` 和 `D:\tools\harmony-cli`；其他机器可设置 `DEVECO_CLI_STUDIO_PATH`，并传入 `-CliPath`。

```powershell
pwsh -File harmony/build-hap.ps1
pwsh -File harmony/build-hap.ps1 -Install -Device 5KLBB25828201743
```

首次使用从 `build-profile.template.json5` 生成本机 `build-profile.json5`，通过已登录的华为开发者账号生成调试证书与设备授权。账号未登录时，先运行 `devecocli auth login`。本机签名配置已被 Git 忽略，切勿提交证书、私钥、密码或本机签名配置。签名 HAP 由调试授权约束到指定设备，不是可供任意设备安装的应用市场发行包。安装时覆盖更新，不执行卸载。

脚本运行模型回归测试及原生签名构建，输出 `dist/harmony/DeskNote-v1.4.3-harmony.hap` 和 `SHA256SUMS.txt`。

## 验证

```powershell
$env:DEVECO_CLI_STUDIO_PATH = 'D:\tools\DevEcoStudio'
node harmony/tests/model.test.cjs
```

13 项模型回归覆盖跨客户端附件格式、Unicode、空便签编码、分块读取、保存失败保留原文件、凭据存储适配、同步方向、首次冲突、强 ETag、412 并发冲突、冲突确认时远端再次变化、禁用重定向与句柄关闭、附件大小／哈希校验。测试运行实际模型源码，鸿蒙平台 API 使用隔离的本机替身；不能代替真机验收。

已在 USB 连接的 MLR-AL10 / HarmonyOS 7.0.0.111 上完成签名 HAP 安装、启动、编辑自动保存、强制停止后内容恢复、主题切换与重启恢复。首次测试发现空字符串原生编码返回值差异，已修复并补回归。真机联网 WebDAV、凭据加解密、实际附件导入／导出及横竖屏等还需要进一步验收。
