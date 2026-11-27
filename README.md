# rubbish T — 软件全量卸载与电脑垃圾清理工具

集成全量软件深度扫描/强制残留卸载，以及 Windows 系统缓存、浏览器/应用缓存、无用孤儿文件夹与大体积垃圾存储识别清理的桌面效率工具。

## rubbish T 的核心能力

### 1. 全量软件扫描与强力卸载
- **全源多核扫描引擎**：
  - `HKLM` / `HKCU`（64 位与 32 位 `WOW6432Node`）及 `HKEY_USERS` 其他已加载用户卸载项
  - 完整识别 **隐藏/系统组件**（`SystemComponent=1`、子组件、补丁、无卸载命令项）
  - Windows Installer 数据库（`Installer\UserData\...\Products` + `msi.dll`）
  - Microsoft Store / UWP / MSIX 应用与本地化名称解析
  - 包管理器与游戏平台（`WinGet`、`Scoop`、`Chocolatey`、`Steam`、`Epic Games`）
  - 快捷方式与自定义目录中的 **绿色/便携/未注册软件**
- **异常/标红条目强力清除**：自动检测已失效或卸载器丢失项，支持直接转入残留扫描与单次 UAC 提权清理（含子进程树追踪与 `.reg` 自动备份）。

### 2. 电脑垃圾与无用存储清理
- **Windows 系统缓存**：用户与系统临时文件（`Temp`）、Windows Update 下载缓存、传递优化缓存、错误报告（WER / CrashDumps / Minidump）、显卡与 DirectX 着色器缓存、缩略图数据库、Windows.old 升级备份与回收站空间检测。
- **应用与浏览器缓存**：Edge / Chrome / Brave / Firefox 网页及 GPU 缓存（绝不误删书签或密码）、pip / npm / NuGet / Yarn 开发缓存及桌面应用纯缓存/日志目录。
- **无用文件夹与孤儿残留**：联动已安装软件清单定位疑似已卸载软件的残留目录，以及各目录长期闲置空文件夹。
- **大体积无用存储**：识别超大 `.dmp` / `.tmp` / `.log` 垃圾文件及下载/桌面旧安装包，并附带清晰“删除影响告知”与安全分级。

## 命令行模式与编译运行

- 直接运行：`build\rubbish T.exe`
- 命令行摘要：
  - `build\rubbish T.exe --scan-summary`
  - `build\rubbish T.exe --junk-summary`
- 重新编译（使用 Windows 内置 .NET Framework 4.x `csc.exe`）：执行 `build.bat`
