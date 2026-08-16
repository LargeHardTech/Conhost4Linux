# conhost — Linux 控制台窗口宿主

[English](README.md) | [简体中文](README.zh-CN.md) | **微软式中文** | [文言文](README.zh-WY.md)

一个 Linux 终端模拟器，那个看起来并表现得像 Windows 控制台宿主（`conhost`）的。使用 **Avalonia 12**、**Porta.Pty**，和 **.NET 10** 构建。作为一个单一的、自包含的可执行文件被装运，为了 Windows 和 Linux 两个平台。

> ⚠️ "conhost" 这个名字与 Windows 自身的控制台宿主相撞了——这个项目是一个独立的、从零开始的实现，具有相同的外观，不是一个围绕任何 Windows 东西的包装器。

## ✨ 特色

- **Windows conhost 外观和感觉**
  - 无边框的窗口，带有一个自定义绘制的 30px 标题栏和经典的 cmd 图标
  - 标题栏上的右键系统菜单（最小化 / 最大化 / 编辑 / 默认值 / 属性 / 关闭）
  - 经典的灰色 3D 滚动条和一个右下角的调整大小手柄
  - 标题跟随终端（经由 OSC 0/2）和壳（例如 `cmd` / `bash`）

- **完整的 VT 终端模拟**
  - 16 色、256 色和真彩（24-bit）SGR 支撑
  - 加粗（带亮索引提升）、暗色、斜体、下划线、反转、闪烁、隐藏
  - 光标移动、插入/删除行和字符、滚动区域（DECSTBM）、另屏（`ESC[?1049h/l`）
  - OSC 窗口标题处理、DSR/DA 响应
  - 5000 行的滚回，带有锁定的并发访问
  - CJK 宽字符精确地占据 2 个格（水平地缩放以保持网格对齐），IME / 中文输入被支持

- **交互**
  - 拖动以选择，`控制+C` 以复制（或者 SIGINT 当没有东西被选择时），`控制+V` / 右键 / 中键以粘贴
  - `PgUp` / `PgDn` 滚动视图，`控制+Home` / `控制+End` 跳转到历史的顶部 / 底部
  - 经典的 xterm 键序列，为了所有功能键 / 编辑键

- **设置对话框**（经由右键 → 属性）
  - 自动地扫描你安装的**等宽**字体
  - 字体大小、经典的 16 色屏幕文字 / 背景调色板
  - 可定制的壳（在 Linux 上默认为 `/bin/bash`，在 Windows 上默认为 `cmd.exe`）

- **单文件发布** —— 托管的 DLL *和* 原生的库（`.dll` / `.so`）被捆绑进一个可执行文件，并在运行时自提取。没有运行时安装的需要。

## 🚀 建筑

需要 **.NET 10 SDK**。

```bash
# 窗户
dotnet 发布 -c 释放 -r 胜利-x64

# Linux
dotnet 发布 -c 放出 -r linux-x64
```

输出是一个单一的可执行文件：

| 平台 | 输出 | 近似大小 |
|---|---|---|
| 窗户 | `conhost.exe` | ~106 MB |
| Linux | `conhost` | ~101 MB |

原生的库按照 RID 被自动地选择（`.dll` 在 窗户 上，`.so` 在 Linux 上），并在首次运行时自提取到 `%TEMP%\.net` / `$HOME/.net`。

**Linux 运行时依赖：** GTK3 运行时库是被要求的（标准的 阿瓦罗尼亚 Linux 依赖）。如果你没有它们：

```bash
# Debian/Ubuntu
sudo apt 安装 libgtk-3-0
# Fedora
sudo dnf 安装 gtk3
# Arch
sudo pacman -S gtk3
```

## ⌨️ 键盘快捷键

| 键 | 动作 |
|---|---|
| `控制+C` | 复制选择，或者 SIGINT 如果没有什么东西被选择 |
| `控制+V` | 从剪贴板粘贴 |
| `控制+A` / `控制+E` | 行开始 / 行结束（由壳处理） |
| `↑ ↓ ← →` | 光标移动 |
| `PgUp` / `PgDn` | 向上 / 向下滚动视图 |
| `控制+Home` / `控制+End` | 跳转到历史顶部 / 底部 |
| `控制+Shift+L` | 清除屏幕（取决于壳） |
| 左键拖动 | 选择文本 |
| 右键 / 中键 | 粘贴 |

## ⚙️ 配置

设置被持久化为 JSON，到：

- **Linux：** `~/.config/conhost-linux/config.json`
- **窗户：** `%USERPROFILE%\.config\conhost-linux\config.json`

```json
{
  "字体家庭": "Consolas",
  "字体大小": 16,
  "DefaultFgArgb": 4291611852,
  "DefaultBgArgb": 4278979596,
  "壳": "/bin/bash",
  "Cwd": "",
  "Cols": 100,
  "Rows": 30
}
```

`DefaultFgArgb` / `DefaultBgArgb` 是 ARGB 的 `uint` 值。壳在 Linux 上默认为 `/bin/bash`，在 窗户 上默认为 `cmd.exe`。

## 🧪 测试

终端模拟器核心（VT 解析器、缓冲区、宽字符处理、另屏、滚动区域、UTF-8 解码）被一个断言套件覆盖：

```bash
dotnet 跑 --项目 /path/to/D:/cache/workbuddy/term-test
```

23 个断言，全部通过。

## 🗂️ 项目布局

```
终端/    终端模拟器核心（缓冲区、VT 解析器、模拟器、PTY 会话、颜色、宽字符）
控制/     终端控制（渲染/输入/选择）+ 经典滚动条
看法/        主要的窗口（无边框 conhost 界面）、设置窗口、AboutWindow
模型/       TerminalTheme + JSON 配置存储（源生成器生成，AOT 友好）
业务逻辑或屏幕级状态容器/   MainViewModel 连接模拟器、PTY 会话和滚动状态
资产/       cmd 图标（从 Windows cmd 提取）作为 png/ico
```

## 📄 许可证

[GPL-3.0](LICENSE) © 2026 巨硬科技

这个项目使用以下的开源组件：

- [Avalonia](https://avaloniaui.net/) — MIT
- [Porta.Pty](https://github.com/tomlm/Porta.Pty) — MIT
- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) — MIT
- .NET 运行时 — MIT（参见 [.NET runtime 许可证](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT)）
