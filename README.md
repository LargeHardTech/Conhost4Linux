# conhost — Linux Console Window Host

**English** | [简体中文](README.zh-CN.md) | [微软式中文](README.zh-MS.md) | [文言文](README.zh-WY.md)

A Linux terminal emulator that looks and behaves like the Windows Console Host (`conhost`). Built with **Avalonia 12**, **Porta.Pty**, and **.NET 10**. Ships as a single self-contained executable for both Windows and Linux.

> ⚠️ The name "conhost" collides with Windows' own console host — this project is an independent, from-scratch implementation with the same look, not a wrapper around anything Windows.

## ✨ Features

- **Windows conhost look & feel**
  - Borderless window with a custom-drawn 30px title bar and the classic cmd icon
  - Right-click system menu on the title bar (minimize / maximize / edit / defaults / properties / close)
  - Classic gray 3D scrollbar and a bottom-right resize grip
  - Title follows the terminal (via OSC 0/2) and the shell (e.g. `cmd` / `bash`)

- **Full VT terminal emulation**
  - 16-color, 256-color and truecolor (24-bit) SGR support
  - Bold (with bright-index lifting), dim, italic, underline, reverse, blink, hidden
  - Cursor movement, insert/delete lines & chars, scroll regions (DECSTBM), alt screen (`ESC[?1049h/l`)
  - OSC window title handling, DSR/DA responses
  - 5000-line scrollback with locked concurrent access
  - CJK wide characters occupy exactly 2 cells (horizontally scaled to stay grid-aligned), IME / Chinese input supported

- **Interaction**
  - Drag to select, `Ctrl+C` to copy (or SIGINT when nothing is selected), `Ctrl+V` / right-click / middle-click to paste
  - `PgUp`/`PgDn` scroll the view, `Ctrl+Home`/`Ctrl+End` jump to top/bottom of history
  - Classic xterm key sequences for all function/editing keys

- **Settings dialog** (via right-click → Properties)
  - Scans your installed **monospace** fonts automatically
  - Font size, classic 16-color screen text/background palette
  - Customizable shell (defaults to `/bin/bash` on Linux, `cmd.exe` on Windows)

- **Single-file publish** — managed DLLs *and* native libraries (`.dll` / `.so`) are bundled into one executable and self-extract at runtime. No runtime installation needed.

## 🚀 Build

Requires the **.NET 10 SDK**.

```bash
# Windows
dotnet publish -c Release -r win-x64

# Linux
dotnet publish -c Release -r linux-x64
```

The output is a single executable:

| Platform | Output | Approx. size |
|---|---|---|
| Windows | `conhost.exe` | ~106 MB |
| Linux | `conhost` | ~101 MB |

Native libraries are chosen automatically per RID (`.dll` on Windows, `.so` on Linux) and self-extract to `%TEMP%\.net` / `$HOME/.net` on first run.

**Linux runtime dependencies:** GTK3 runtime libraries are required (standard Avalonia Linux dependency). If you don't have them:

```bash
# Debian/Ubuntu
sudo apt install libgtk-3-0
# Fedora
sudo dnf install gtk3
# Arch
sudo pacman -S gtk3
```

## ⌨️ Keyboard shortcuts

| Key | Action |
|---|---|
| `Ctrl+C` | Copy selection, or SIGINT if nothing selected |
| `Ctrl+V` | Paste from clipboard |
| `Ctrl+A` / `Ctrl+E` | Line start / end (handled by shell) |
| `↑ ↓ ← →` | Cursor movement |
| `PgUp` / `PgDn` | Scroll view up / down |
| `Ctrl+Home` / `Ctrl+End` | Jump to history top / bottom |
| `Ctrl+Shift+L` | Clear screen (shell-dependent) |
| Left-drag | Select text |
| Right-click / Middle-click | Paste |

## ⚙️ Configuration

Settings are persisted as JSON to:

- **Linux:** `~/.config/conhost-linux/config.json`
- **Windows:** `%USERPROFILE%\.config\conhost-linux\config.json`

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

`DefaultFgArgb` / `DefaultBgArgb` are ARGB `uint` values. `Shell` defaults to `/bin/bash` on Linux and `cmd.exe` on Windows.

## 🧪 Tests

The terminal emulator core (VT parser, buffer, wide-char handling, alt screen, scroll regions, UTF-8 decoding) is covered by an assertion suite:

```bash
dotnet run --project /path/to/D:/cache/workbuddy/term-test
```

23 assertions, all passing.

## 🗂️ Project layout

```
Terminals/    Terminal emulator core (buffer, VT parser, emulator, PTY session, color, wide-char)
Controls/     TerminalControl (render/input/selection) + classic scrollbar
Views/        MainWindow (borderless conhost UI), SettingsWindow, AboutWindow
Models/       TerminalTheme + JSON config store (source-generated, AOT-friendly)
ViewModels/   MainViewModel wiring emulator, PTY session and scroll state
Assets/       cmd icon (extracted from Windows cmd) as png/ico
```

## 📄 License

[GPL-3.0](LICENSE) © 2026 LargeHardTech

This project uses the following open-source components:

- [Avalonia](https://avaloniaui.net/) — MIT
- [Porta.Pty](https://github.com/tomlm/Porta.Pty) — MIT
- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) — MIT
- .NET runtime — MIT (see [.NET runtime license](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT))
