# conhost — Linux 控制台窗口主机

[English](README.md) | **简体中文** | [微软式中文](README.zh-MS.md) | [文言文](README.zh-WY.md)

一个长得和 Windows 控制台窗口主机（`conhost`）一模一样的 Linux 终端模拟器。基于 **Avalonia 12** + **Porta.Pty** + **.NET 10** 构建，Windows 和 Linux 都支持单文件发布。

> ⚠️ 项目名与 Windows 自带的 conhost 同名，但这是一个独立、从零实现的终端模拟器，只模仿外观，与 Windows 内部组件无关。

## ✨ 功能特性

- **Windows conhost 外观**
  - 无边框窗口 + 自绘 30px 标题栏 + 经典 cmd 图标
  - 标题栏右键弹出系统菜单（最小化 / 最大化 / 编辑 / 默认值 / 属性 / 关闭）
  - 经典灰色 3D 滚动条 + 右下角 resize 手柄
  - 窗口标题跟随终端（OSC 0/2）和 shell（`cmd` / `bash` 等）动态更新

- **完整 VT 终端模拟**
  - 16 色、256 色、真彩色（24-bit）SGR 支持
  - 加粗（暗色自动提亮）、暗色、斜体、下划线、反色、闪烁、隐藏
  - 光标移动、插入/删除行列、滚动区域（DECSTBM）、alt screen（`ESC[?1049h/l`）
  - OSC 窗口标题、DSR/DA 应答
  - 5000 行滚动历史（跨线程加锁）
  - 中文等宽字符精确占 2 格（水平缩放对齐网格），支持 IME / 中文输入

- **交互**
  - 拖选文本，`Ctrl+C` 复制（无选中时发送 SIGINT），`Ctrl+V` / 右键 / 中键粘贴
  - `PgUp` / `PgDn` 滚动视图，`Ctrl+Home` / `Ctrl+End` 跳到历史顶部 / 底部
  - 全部功能键 / 编辑键的标准 xterm 键码

- **设置对话框**（右键 → 属性）
  - 自动扫描系统中已安装的**等宽字体**
  - 字号、经典 16 色屏幕文字 / 背景配色
  - 可自定义 shell（Linux 默认 `/bin/bash`，Windows 默认 `cmd.exe`）

- **单文件发布** —— 托管 DLL 和原生库（`.dll` / `.so`）全部打进一个可执行文件，运行时自解压，无需安装 .NET 运行时。

## 🚀 构建

需要 **.NET 10 SDK**。

```bash
# Windows
dotnet publish -c Release -r win-x64

# Linux
dotnet publish -c Release -r linux-x64
```

输出为单个可执行文件：

| 平台 | 输出 | 体积 |
|---|---|---|
| Windows | `conhost.exe` | 约 106 MB |
| Linux | `conhost` | 约 101 MB |

原生库按目标平台自动选择（Windows 打 `.dll`，Linux 打 `.so`），首次运行自解压到 `%TEMP%\.net`（Windows）/ `$HOME/.net`（Linux）。

**Linux 运行依赖：** 需要 GTK3 运行时（Avalonia 在 Linux 的标准依赖）：

```bash
# Debian/Ubuntu
sudo apt install libgtk-3-0
# Fedora
sudo dnf install gtk3
# Arch
sudo pacman -S gtk3
```

## ⌨️ 快捷键

| 按键 | 动作 |
|---|---|
| `Ctrl+C` | 复制选中文本；无选中时发送 SIGINT |
| `Ctrl+V` | 粘贴剪贴板内容 |
| `Ctrl+A` / `Ctrl+E` | 行首 / 行尾（由 shell 处理） |
| `↑ ↓ ← →` | 光标移动 |
| `PgUp` / `PgDn` | 视图上 / 下滚动 |
| `Ctrl+Home` / `Ctrl+End` | 跳到历史顶部 / 底部 |
| `Ctrl+Shift+L` | 清屏（取决于 shell） |
| 左键拖拽 | 选择文本 |
| 右键 / 中键 | 粘贴 |

## ⚙️ 配置

设置以 JSON 格式持久化：

- **Linux：** `~/.config/conhost-linux/config.json`
- **Windows：** `%USERPROFILE%\.config\conhost-linux\config.json`

```json
{
  "FontFamily": "Consolas",
  "FontSize": 16,
  "DefaultFgArgb": 4291611852,
  "DefaultBgArgb": 4278979596,
  "Shell": "/bin/bash",
  "Cwd": "",
  "Cols": 100,
  "Rows": 30
}
```

`DefaultFgArgb` / `DefaultBgArgb` 是 ARGB 格式的 `uint` 值。`Shell` 在 Linux 上默认为 `/bin/bash`，Windows 上默认为 `cmd.exe`。

## 🧪 测试

终端模拟器核心（VT 解析器、缓冲区、宽字符、alt screen、滚动区域、UTF-8 解码）有独立断言测试：

```bash
dotnet run --project D:/cache/workbuddy/term-test
```

23 项断言全部通过。

## 🗂️ 项目结构

```
Terminals/    终端模拟器核心（缓冲区、VT 解析器、模拟器、PTY 会话、颜色、宽字符）
Controls/     TerminalControl（渲染/输入/选择）+ 经典滚动条
Views/        MainWindow（无边框 conhost 界面）、SettingsWindow、AboutWindow
Models/       TerminalTheme + JSON 配置存储（source-generator，兼容 AOT）
ViewModels/   MainViewModel（桥接模拟器、PTY 会话与滚动条状态）
Assets/       cmd 图标（从 Windows cmd 提取）png/ico 两版
```

## 📄 许可证

[GPL-3.0](LICENSE) © 2026 LargeHardTech

本项目使用的开源组件：

- [Avalonia](https://avaloniaui.net/) — MIT
- [Porta.Pty](https://github.com/tomlm/Porta.Pty) — MIT
- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) — MIT
- .NET 运行时 — MIT（见 [.NET runtime 许可](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT)）
