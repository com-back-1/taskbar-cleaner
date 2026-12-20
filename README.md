# ⚡ Taskbar Cleaner（任务栏一键清场）

![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D6?logo=windows)
![Framework](https://img.shields.io/badge/.NET%20Framework-4.x%20Built--in-512BD4)
![Dependencies](https://img.shields.io/badge/Dependencies-Zero-10B981)
![License](https://img.shields.io/badge/License-MIT-F59E0B)

> 一个**零外部依赖、仅 ~50KB** 的 Windows 原生极简悬浮小工具，支持通过**桌面快捷方式**一键优雅关闭或强制清理桌面底部（任务栏）所有正在运行的软件窗口，并内置**可视化白名单永久保留**与**系统外壳安全防误杀保护**。

A lightweight (~50KB), zero-dependency native Windows floating utility to close all running taskbar applications with a single click—featuring persistent process whitelisting, graceful `WM_CLOSE` & force-kill modes, and hardcore protection for Windows Explorer & OS shell processes.

---

## ✨ 核心特性 (Features)

- **⚡ 一键优雅清场**：向任务栏上所有未勾选保留的应用发送标准 `WM_CLOSE` 关闭信号，有未保存文档的软件会正常弹出保存提示，不丢数据。
- **🔥 强制秒关残留**：遇到无响应或卡死软件，可一键强制终止对应进程（内置 Windows 核心进程硬保护）。
- **🛡 一键白名单保留（永久记忆）**：
  - 实时扫描并提取任务栏应用的**真实高清图标**、窗口标题与进程名。
  - 点击任意软件右侧的 **「保留」** 按钮即可切换为 **`🛡 已保留`**（自动持久化保存至本地 `whitelist.txt`，下次清理自动跳过微信、浏览器或主力 IDE）。
- **🗕 仅最小化全部**：提供“只收起不关闭”快捷按钮，一键清爽桌面但保持后台运行。
- **🔒 系统级安全防护**：
  - 智能通过 `DwmGetWindowAttribute(DWMWA_CLOAKED)` 过滤后台挂起的 UWP 伪窗口与 `TextInputHost` 等隐藏宿主。
  - 精准解析 `ApplicationFrameHost` 下的真实 UWP 子进程（如系统设置、计算器等）。
  - **防黑屏保护**：对于打开的“文件资源管理器”文件夹窗口，仅安全关闭文件夹窗口本身，**绝不终止 `explorer.exe` 桌面外壳进程**。
- **🚀 零依赖极速构建**：无需安装 Visual Studio 或任何第三方库，直接利用 Windows 10/11 系统自带的 `.NET Framework` 编译器 1 秒编译并自动创建专属图标的桌面快捷方式。

---

## 🚀 快速开始 (Quick Start)

### 方式一：双击一键安装（推荐）

1. 克隆或下载本仓库到本地：
   ```bash
   git clone https://github.com/com-back-1/taskbar-cleaner.git
   cd taskbar-cleaner
   ```
2. 直接双击运行目录中的 **`install.bat`**（或在终端执行 `powershell -ExecutionPolicy Bypass -File .\build.ps1`）。
3. 脚本将在 **1~2 秒内**自动完成：
   - 生成多尺寸高清矢量图标 `app.ico`
   - 编译原生无黑框独立程序 `TaskbarCleaner.exe`
   - 在您的 Windows 桌面上创建 **「一键清理任务栏」** 快捷方式并启动悬浮面板！

> 💡 **小技巧**：您还可以右键桌面上的 **「一键清理任务栏」** 快捷方式 → 选择 **「固定到任务栏」**，实现随时单击唤出清场面板。

---

### 方式二：命令行静默一键清场（进阶用法）

除了可视化悬浮面板外，`TaskbarCleaner.exe` 还支持命令行参数一键自动执行并退出（非常适合绑定全局快捷键或下班脚本）：

```powershell
# 静默优雅关闭所有未加入白名单的任务栏软件，完成后自动退出
.\TaskbarCleaner.exe --clean

# 强制秒关所有未加入白名单的任务栏软件（仍严格保护系统核心进程与白名单），完成后自动退出
.\TaskbarCleaner.exe --force
```

---

## 📂 项目结构 (Project Structure)

```text
taskbar-cleaner/
├── TaskbarCleaner.cs      # 主程序源码（WPF 无边框圆角悬浮 UI + Win32/DWM 任务栏窗口扫描与清理引擎）
├── GenerateIcon.cs        # 多尺寸 (16x16 ~ 256x256) 高清渐变图标生成器源码
├── build.ps1              # PowerShell 自动化构建与桌面快捷方式生成脚本
├── install.bat            # Windows 双击一键编译安装入口
├── app.ico                # 应用程序与桌面快捷方式专属图标
├── whitelist.example.txt  # 白名单配置文件示例（运行时自动生成 whitelist.txt）
└── LICENSE                # MIT 开源许可证
```

---

## 🛡️ 安全机制说明 (Safety Architecture)

为了确保在“强制秒关”模式下也不会影响 Windows 系统稳定性，程序内置了双重保护：

1. **用户白名单 (`whitelist.txt`)**：所有在界面中标记为 `🛡 已保留` 的进程名都会被完全跳过。
2. **系统核心硬保护名单 (`ProtectedSystemProcesses`)**：包括 `explorer`、`dwm`、`ApplicationFrameHost`、`csrss`、`winlogon`、`sihost`、`ShellExperienceHost`、`StartMenuExperienceHost`、`SearchHost` 等核心进程被硬编码禁止执行 `Process.Kill()`。

---

## 📄 开源协议 (License)

本项目基于 [MIT License](./LICENSE) 开源，欢迎自由使用、修改与提交 PR！
