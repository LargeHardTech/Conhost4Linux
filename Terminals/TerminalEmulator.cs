using System;
using System.Collections.Generic;
using System.Text;

namespace conhost.Terminals;

/// <summary>
/// 终端模拟器：整合主/alt 缓冲、VT 解析器、SGR 状态与事件通知。
/// 输出字节流 → Process() → 屏幕缓冲更新 → 事件通知 UI。
/// </summary>
public sealed class TerminalEmulator
{
    private readonly TerminalBuffer _main = new();
    private readonly TerminalBuffer _alt = new();
    private readonly VtParser _parser;
    private readonly UTF8Encoding _utf8 = new(false, false);
    private readonly Decoder _decoder;

    public int Cols { get; private set; } = 80;
    public int Rows { get; private set; } = 24;

    /// <summary>当前活跃缓冲（alt screen 切换后指向 alt）。</summary>
    public TerminalBuffer Active => _alt.IsAltScreen ? _alt : _main;

    public string WindowTitle { get; private set; } = "";

    // 事件
    public event Action? ContentsChanged;
    public event Action<string>? TitleChanged;
    public event Action? Bell;
    public event Action<string>? AnswerData;    // 应答数据（写回 PTY）

    // 当前 SGR 状态
    private int _curFg = TerminalColor.Default;     // ARGB
    private int _curBg = TerminalColor.Default;
    private int _curFgIndex = -1;                   // -1=default, -2=truecolor, 0-255=索引
    private int _curBgIndex = -1;
    private bool _curBold, _curDim, _curItalic, _curUnderline, _curReverse, _curBlink, _curHidden;

    private int _savedX, _savedY;
    private bool _altInUse;

    public TerminalEmulator(int cols = 80, int rows = 24)
    {
        Cols = cols;
        Rows = rows;
        _main.Resize(cols, rows);
        _alt.Resize(cols, rows);
        _parser = new VtParser(this);
        _decoder = _utf8.GetDecoder();
    }

    // ---------- 输入 ----------

    public void Resize(int cols, int rows)
    {
        if (cols < 2) cols = 2;
        if (rows < 1) rows = 1;
        if (cols == Cols && rows == Rows) return;
        Cols = cols;
        Rows = rows;
        _main.Resize(cols, rows);
        _alt.Resize(cols, rows);
        _decoder.Reset(); // 避免跨 resize 的半个 UTF-8 字符
        ContentsChanged?.Invoke();
    }

    /// <summary>喂入来自 PTY 的原始字节。</summary>
    public void Process(byte[] data, int offset, int count)
    {
        if (count <= 0) return;
        int maxChars = count * 2;
        if (maxChars < 16) maxChars = 16;
        var chars = new char[maxChars];
        int used = _decoder.GetChars(data, offset, count, chars, 0, flush: false);
        for (int i = 0; i < used; i++) _parser.ProcessChar(chars[i]);
        ContentsChanged?.Invoke();
    }

    /// <summary>UTF-8 直接处理（测试/调试用；真实输入走 PTY 字节流）。</summary>
    public void FeedText(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        _decoder.Reset();
        foreach (char c in text) _parser.ProcessChar(c);
        ContentsChanged?.Invoke();
    }

    // ---------- 基本写入（解析器调用） ----------

    public void Print(char c)
    {
        if (c == '\0') return; // 宽字符占位
        var cell = BuildCell(c);
        Active.PutChar(c, cell, out _);
    }

    private TerminalCell BuildCell(char c)
    {
        int fg = _curFg;
        int bg = _curBg;
        // bold 且当前是暗色索引 → 提亮
        if (_curBold && _curFgIndex >= 0 && _curFgIndex < 8)
        {
            fg = TerminalColor.FromIndex(_curFgIndex + 8);
        }
        if (_curDim && _curFgIndex >= 0 && _curFgIndex >= 8)
        {
            fg = TerminalColor.FromIndex(_curFgIndex - 8);
        }
        return new TerminalCell
        {
            Char = c,
            Fg = fg,
            Bg = bg,
            Bold = _curBold,
            Dim = _curDim,
            Italic = _curItalic,
            Underline = _curUnderline,
            Reverse = _curReverse,
            Blink = _curBlink,
            Hidden = _curHidden,
        };
    }

    public void Backspace() => Active.Backspace();
    public void Tab() => Active.Tab();
    public void LineFeed() => Active.LineFeed();
    public void CarriageReturn() => Active.CarriageReturn();

    // ---------- 光标 ----------

    public void CursorMove(int dx, int dy)
    {
        var b = Active;
        b.CursorX = Math.Clamp(b.CursorX + dx, 0, b.Cols - 1);
        b.CursorY = Math.Clamp(b.CursorY + dy, 0, b.Rows - 1);
    }

    public void CursorLineUp(int n)
    {
        var b = Active;
        b.CursorY = Math.Clamp(b.CursorY - n, 0, b.Rows - 1);
        b.CursorX = 0;
    }

    public void CursorLineDown(int n)
    {
        var b = Active;
        b.CursorY = Math.Clamp(b.CursorY + n, 0, b.Rows - 1);
        b.CursorX = 0;
    }

    public void CursorColumn(int col)
    {
        var b = Active;
        b.CursorX = Math.Clamp(col, 0, b.Cols - 1);
    }

    public void CursorRow(int row)
    {
        var b = Active;
        b.CursorY = Math.Clamp(row, 0, b.Rows - 1);
    }

    public void CursorPosition(int row, int col)
    {
        var b = Active;
        b.CursorY = Math.Clamp(row, 0, b.Rows - 1);
        b.CursorX = Math.Clamp(col, 0, b.Cols - 1);
    }

    public void SaveCursor()
    {
        var b = Active;
        _savedX = b.CursorX;
        _savedY = b.CursorY;
    }

    public void RestoreCursor()
    {
        var b = Active;
        b.CursorX = Math.Clamp(_savedX, 0, b.Cols - 1);
        b.CursorY = Math.Clamp(_savedY, 0, b.Rows - 1);
    }

    // ---------- 清屏 / 滚动 ----------

    public void ClearScreen(int mode)
    {
        var b = Active;
        b.ClearScreen(mode);
        if (mode == 3) { /* 已清历史 */ }
    }

    public void ClearLine(int mode) => Active.ClearLine(mode);

    public void ScrollUp(int n) => Active.ScrollUpInRegion(n);
    public void ScrollDown(int n) => Active.ScrollDownInRegion(n);

    public void InsertLines(int n) => Active.InsertLines(n);
    public void DeleteLines(int n) => Active.DeleteLines(n);
    public void DeleteChars(int n) => Active.DeleteChars(n);
    public void EraseChars(int n) => Active.EraseChars(n);
    public void InsertChars(int n) => Active.InsertChars(n);

    public void SetScrollRegion(int top, int bottom)
    {
        var b = Active;
        int t = Math.Clamp(top, 0, b.Rows - 1);
        int bt = bottom <= 0 ? b.Rows - 1 : Math.Clamp(bottom - 1, 0, b.Rows - 1);
        if (bt < t) bt = t;
        b.ScrollTop = t;
        b.ScrollBottom = bt;
        b.CursorX = 0;
        b.CursorY = 0;
    }

    // ---------- SGR ----------

    public void SetSgr(IReadOnlyList<int> p)
    {
        int i = 0;
        while (i < p.Count)
        {
            int code = p[i];
            switch (code)
            {
                case 0:
                    _curFg = TerminalColor.Default; _curFgIndex = -1;
                    _curBg = TerminalColor.Default; _curBgIndex = -1;
                    _curBold = _curDim = _curItalic = _curUnderline = _curReverse = _curBlink = _curHidden = false;
                    break;
                case 1: _curBold = true; _curDim = false; break;
                case 2: _curDim = true; _curBold = false; break;
                case 3: _curItalic = true; break;
                case 4: _curUnderline = true; break;
                case 5: _curBlink = true; break;
                case 7: _curReverse = true; break;
                case 8: _curHidden = true; break;
                case 9: break; // strike（忽略）
                case 21: break;
                case 22: _curBold = _curDim = false; break;
                case 23: _curItalic = false; break;
                case 24: _curUnderline = false; break;
                case 25: _curBlink = false; break;
                case 27: _curReverse = false; break;
                case 28: _curHidden = false; break;
                case 30: case 31: case 32: case 33: case 34: case 35: case 36: case 37:
                    _curFgIndex = code - 30; _curFg = TerminalColor.FromIndex(_curFgIndex); break;
                case 38:
                    i = SetExtendedColor(p, i, true);
                    break;
                case 39:
                    _curFg = TerminalColor.Default; _curFgIndex = -1; break;
                case 40: case 41: case 42: case 43: case 44: case 45: case 46: case 47:
                    _curBgIndex = code - 40; _curBg = TerminalColor.FromIndex(_curBgIndex); break;
                case 48:
                    i = SetExtendedColor(p, i, false);
                    break;
                case 49:
                    _curBg = TerminalColor.Default; _curBgIndex = -1; break;
                case 90: case 91: case 92: case 93: case 94: case 95: case 96: case 97:
                    _curFgIndex = code - 90 + 8; _curFg = TerminalColor.FromIndex(_curFgIndex); break;
                case 100: case 101: case 102: case 103: case 104: case 105: case 106: case 107:
                    _curBgIndex = code - 100 + 8; _curBg = TerminalColor.FromIndex(_curBgIndex); break;
                default: break;
            }
            i++;
        }
    }

    private int SetExtendedColor(IReadOnlyList<int> p, int i, bool isFg)
    {
        // p[i] == 38/48，后面可能是 ;5;n 或 ;2;r;g;b
        if (i + 1 >= p.Count) return i;
        int mode = p[i + 1];
        if (mode == 5 && i + 2 < p.Count)
        {
            int idx = Math.Clamp(p[i + 2], 0, 255);
            if (isFg) { _curFgIndex = idx; _curFg = TerminalColor.FromIndex(idx); }
            else { _curBgIndex = idx; _curBg = TerminalColor.FromIndex(idx); }
            return i + 2;
        }
        if (mode == 2 && i + 4 < p.Count)
        {
            int r = Math.Clamp(p[i + 2], 0, 255);
            int g = Math.Clamp(p[i + 3], 0, 255);
            int b = Math.Clamp(p[i + 4], 0, 255);
            int argb = TerminalColor.Rgb((byte)r, (byte)g, (byte)b);
            if (isFg) { _curFgIndex = -2; _curFg = argb; }
            else { _curBgIndex = -2; _curBg = argb; }
            return i + 4;
        }
        return i;
    }

    // ---------- 模式（DEC 私有模式等） ----------

    public void SetMode(bool isPrivate, IReadOnlyList<int> p, bool enable)
    {
        foreach (var m in p)
        {
            switch (m)
            {
                case 7: Active.AutoWrap = enable; break;
                case 25:
                    CursorVisible = enable;
                    break;
                case 1049:
                case 47:
                    SwitchAltScreen(enable);
                    break;
                case 1: break; // 应用光标键（简化处理）
                case 1000: case 1002: case 1003: case 1004: case 1005: case 1006: break; // 鼠标模式（忽略）
                default: break;
            }
        }
        ContentsChanged?.Invoke();
    }

    /// <summary>光标可见性（供 UI 显示）。</summary>
    public bool CursorVisible { get; private set; } = true;

    private void SwitchAltScreen(bool enable)
    {
        if (enable == _altInUse) return;
        _altInUse = enable;
        if (enable)
        {
            _alt.ClearAll();
            _alt.SetAltScreen(true, _main);
        }
        else
        {
            _alt.SetAltScreen(false, _main);
        }
        ContentsChanged?.Invoke();
    }

    // ---------- 应答 / OSC / 杂项 ----------

    public void Answer(string data) => AnswerData?.Invoke(data);

    public void AnswerCursorPosition()
    {
        var b = Active;
        Answer($"\x1b[{b.CursorY + 1};{b.CursorX + 1}R");
    }

    public void OscReceived(int command, string data)
    {
        switch (command)
        {
            case 0:
            case 2:
                WindowTitle = data;
                TitleChanged?.Invoke(data);
                break;
            case 7: break; // cwd，忽略
            case 8: break; // hyperlink，忽略
            case 10: case 11: break; // 动态颜色，忽略
            case 52: break; // 剪贴板，忽略
        }
    }

    public void RingBell() => Bell?.Invoke();

    public void WindowOp(IReadOnlyList<int> p)
    {
        // 窗口操作：title 相关可忽略，resize 请求由 UI 决定
        switch (Param0(p))
        {
            case 18: Answer($"\x1b[8;{Rows};{Cols}t"); break; // 报告窗口大小
            case 19: Answer($"\x1b[9;{Cols};{Rows}t"); break; // 报告字符区大小
        }
    }

    private static int Param0(IReadOnlyList<int> p) => p.Count > 0 ? p[0] : 0;

    public void FullReset()
    {
        _main.ClearAll();
        _alt.ClearAll();
        _main.Scrollback.Clear();
        _main.ViewOffset = 0;
        _altInUse = false;
        _curFg = TerminalColor.Default; _curFgIndex = -1;
        _curBg = TerminalColor.Default; _curBgIndex = -1;
        _curBold = _curDim = _curItalic = _curUnderline = _curReverse = _curBlink = _curHidden = false;
        _main.ScrollTop = 0; _main.ScrollBottom = _main.Rows - 1;
        _alt.ScrollTop = 0; _alt.ScrollBottom = _alt.Rows - 1;
        _decoder.Reset();
        CursorVisible = true;
        ContentsChanged?.Invoke();
    }

    // ---------- 视图辅助 ----------

    /// <summary>用户在历史中滚动。delta 行数（正=向上）。</summary>
    public void ScrollView(int delta)
    {
        var b = Active;
        int maxOffset = b.Scrollback.Count;
        b.ViewOffset = Math.Clamp(b.ViewOffset + delta, 0, maxOffset);
        ContentsChanged?.Invoke();
    }
}
