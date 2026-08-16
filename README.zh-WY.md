# conhost — Linux 控制台之窗口宿主

[English](README.md) | [简体中文](README.zh-CN.md) | [微软式中文](README.zh-MS.md) | **文言文**

仿 Windows 控制台窗口宿主（`conhost`）之貌之 Linux 终端模拟器也。以 **Avalonia 十二**、**Porta.Pty**、**.NET 十**为基，Windows 与 Linux 皆可单文件发布。

> ⚠️ 名之"conhost"，与 Windows 本家控制台宿主同；然此为独立自创之器，唯摹其形，非裹其里也。

## ✨ 功能之要

- **Windows conhost 之貌**
  - 无框之窗，手绘三十之标题栏，配以经典 cmd 图标
  - 标题栏右击，可出系统之菜单（最小化 / 最大化 / 编辑 / 默认值 / 属性 / 关闭）
  - 灰色 3D 之滚动条，右下角有调形之柄
  - 窗口之题，随终端（OSC 0/2）与 shell（如 `cmd` / `bash`）而动

- **完整 VT 终端之拟**
  - 十六色、二百五十六色、真彩（二十四位）SGR，无不备
  - 加粗（暗色自提亮）、幽暗、斜体、下划、反色、闪烁、隐匿
  - 光标之移、行列之插删、滚动之域（DECSTBM）、另屏（`ESC[?1049h/l`）
  - OSC 之题、DSR/DA 之应
  - 滚史五千行（跨线程加锁）
  - 中文宽字恰占二格（横缩以齐网格），IME 与中文之输，皆可

- **交 互**
  - 拖而选之，`Ctrl+C` 以复制（无选则发 SIGINT），`Ctrl+V`、右击、中击以粘
  - `PgUp` / `PgDn` 以滚其视，`Ctrl+Home` / `Ctrl+End` 以溯其史
  - 诸功能键、编辑键，悉遵 xterm 之码

- **设置之窗**（右击 → 属性）
  - 自动遍扫所装之**等宽**字体
  - 字之大小、经典十六色文字 / 背景之板
  - shell 亦可自定（Linux 默认 `/bin/bash`，Windows 默认 `cmd.exe`）

- **单文件发布** —— 托管 DLL 与原生库（`.dll` / `.so`）尽纳一执行文件，运行之时自解压，无需安装 .NET 运行时。

## 🚀 构 建

需 **.NET 十 SDK**。

```bash
# Windows
dotnet publish -c Release -r win-x64

# Linux
dotnet publish -c Release -r linux-x64
```

所出者，单执行文件也：

| 平台 | 所出 | 约其大 |
|---|---|---|
| Windows | `conhost.exe` | ~106 MB |
| Linux | `conhost` | ~101 MB |

原生库随目标平台自选（Windows 携 `.dll`，Linux 携 `.so`），首度运行自解压至 `%TEMP%\.net`（Windows）/ `$HOME/.net`（Linux）。

**Linux 运行之赖：** 需 GTK3 运行时库（Avalonia 在 Linux 之常例）：

```bash
# Debian/Ubuntu
sudo apt install libgtk-3-0
# Fedora
sudo dnf install gtk3
# Arch
sudo pacman -S gtk3
```

## ⌨️ 键 捷

| 键 | 所行 |
|---|---|
| `Ctrl+C` | 复制所选；无选则发 SIGINT |
| `Ctrl+V` | 粘剪贴板之文 |
| `Ctrl+A` / `Ctrl+E` | 行首 / 行尾（由 shell 为之） |
| `↑ ↓ ← →` | 光标之移 |
| `PgUp` / `PgDn` | 视之上下滚 |
| `Ctrl+Home` / `Ctrl+End` | 溯史之顶 / 底 |
| `Ctrl+Shift+L` | 清屏（视 shell 而定） |
| 左键拖拽 | 择其文 |
| 右击 / 中击 | 粘 贴 |

## ⚙️ 配 置

设置以 JSON 存之：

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

`DefaultFgArgb` / `DefaultBgArgb` 为 ARGB 之 `uint`。`Shell` 于 Linux 默为 `/bin/bash`，于 Windows 默为 `cmd.exe`。

## 🧪 试 验

终端拟之核心（VT 解析、缓冲、宽字、另屏、滚动之域、UTF-8 之译）有独立断言之试：

```bash
dotnet run --project D:/cache/workbuddy/term-test
```

二十三断言，俱过。

## 🗂️ 结 构

```
Terminals/    终端拟之核心（缓冲、VT 解析、拟者、PTY 会、色、宽字）
Controls/     TerminalControl（绘/入/择）+ 经典滚动条
Views/        MainWindow（无框 conhost 之面）、SettingsWindow、AboutWindow
Models/       TerminalTheme + JSON 配置之存（源生之器，AOT 相容）
ViewModels/   MainViewModel（连拟者、PTY 会与滚动之态）
Assets/       cmd 图标（取自 Windows cmd）png/ico 两式
```

## 📄 许 可

[GPL-3.0](LICENSE) © 2026 LargeHardTech

本项目所用开源之件：

- [Avalonia](https://avaloniaui.net/) — MIT
- [Porta.Pty](https://github.com/tomlm/Porta.Pty) — MIT
- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) — MIT
- .NET 运行时 — MIT（见 [.NET runtime 许可](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT)）
