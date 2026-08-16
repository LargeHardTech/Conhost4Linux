using System;
using System.Collections.Generic;
using System.Text;

namespace conhost.Terminals;

/// <summary>
/// ANSI/VT 序列解析器：逐字符喂入，解析出控制字符、CSI、OSC 序列并驱动 TerminalEmulator。
/// 采用经典状态机（Ground / ESC / CSI / OSC）。
/// </summary>
public sealed class VtParser
{
    private enum State { Ground, Esc, Csi, Osc, OscEsc }

    private readonly TerminalEmulator _emu;
    private State _state = State.Ground;
    private readonly List<int> _params = new();
    private readonly StringBuilder _paramBuf = new();
    private readonly StringBuilder _oscBuf = new();
    private char _csiFinal;
    private bool _csiPrivate;   // 是否有 '?' '>' '=' 等私有前缀
    private int _oscCommand;
    private bool _oscInData;    // OSC 命令数字后已遇到 ';'，进入数据段（';' 不再追加）

    public VtParser(TerminalEmulator emulator)
    {
        _emu = emulator;
    }

    /// <summary>一次性处理一批字符。</summary>
    public void Process(string s)
    {
        foreach (char c in s) ProcessChar(c);
    }

    public void ProcessChar(char c)
    {
        switch (_state)
        {
            case State.Ground:
                if (c == 0x1B) { _state = State.Esc; return; }
                if (c < 0x20 || c == 0x7F) { HandleControl(c); return; }
                _emu.Print(c);
                return;

            case State.Esc:
                switch (c)
                {
                    case '[': _state = State.Csi; _params.Clear(); _paramBuf.Clear(); _csiPrivate = false; return;
                    case ']': _state = State.Osc; _oscCommand = -1; _oscInData = false; _oscBuf.Clear(); return;
                    case '7': _emu.SaveCursor(); _state = State.Ground; return;
                    case '8': _emu.RestoreCursor(); _state = State.Ground; return;
                    case '(': case ')': case '*': case '+': _state = State.Ground; return; // 字符集选择，忽略
                    case '=': case '>': _state = State.Ground; return; // 键盘模式，忽略
                    case '\\': _state = State.Ground; return; // ST
                    case 'c': _emu.FullReset(); _state = State.Ground; return;
                    default: _state = State.Ground; return; // 其余 ESC 序列忽略
                }

            case State.Csi:
                if (c >= 0x30 && c <= 0x39) { _paramBuf.Append(c); return; }
                if (c == ';' || c == ':') { PushParam(); _paramBuf.Append(';'); return; }
                if (c == '?' || c == '>' || c == '=' || c == '<' || c == '!' || c == '"' || c == '#')
                {
                    if (c == '?') _csiPrivate = true;
                    if (c != ';') { /* 私有前缀，仅记录 '?'，其余忽略 */ }
                    return;
                }
                if (c >= 0x20 && c <= 0x2F) return; // 中间字节，忽略
                if (c >= 0x40 && c <= 0x7E)
                {
                    PushParam();
                    _csiFinal = c;
                    ExecuteCsi();
                    _state = State.Ground;
                    return;
                }
                _state = State.Ground; // 意外字节
                return;

            case State.Osc:
                if (c == 0x07) { ExecuteOsc(); _state = State.Ground; _oscInData = false; return; }
                if (c == 0x1B) { _state = State.OscEsc; _oscInData = false; return; }
                if (c == 0x0A || c == 0x0D) { /* 忽略换行 */ return; }
                if (_oscCommand < 0)
                {
                    // 还在读命令数字
                    if (c >= '0' && c <= '9')
                        _oscCommand = (_oscCommand == -1 ? 0 : _oscCommand) * 10 + (c - '0');
                    else if (c == ';')
                    {
                        if (_oscCommand == -1) _oscCommand = 0;
                        _oscInData = true; // 进入数据段
                    }
                    else
                    {
                        _state = State.Ground; _oscInData = false; return;
                    }
                }
                else if (!_oscInData && c == ';')
                {
                    // 命令数字后的第一个分号是命令/数据分隔符
                    _oscInData = true;
                }
                else
                {
                    _oscBuf.Append(c);
                }
                return;

            case State.OscEsc:
                if (c == '\\') { ExecuteOsc(); }
                _state = State.Ground;
                return;
        }
    }

    private void PushParam()
    {
        string s = _paramBuf.ToString().Trim(';');
        _paramBuf.Clear();
        if (s.Length == 0)
        {
            _params.Add(0);
            return;
        }
        foreach (var part in s.Split(';', StringSplitOptions.None))
        {
            _params.Add(part.Length == 0 ? 0 : int.TryParse(part, out int v) ? v : 0);
        }
    }

    private int Param(int index, int defaultValue)
    {
        if (index >= _params.Count) return defaultValue;
        int v = _params[index];
        return v == 0 ? defaultValue : v;
    }

    private void ExecuteCsi()
    {
        switch (_csiFinal)
        {
            case 'A': _emu.CursorMove(0, -Param(0, 1)); break;
            case 'B': _emu.CursorMove(0, Param(0, 1)); break;
            case 'C': _emu.CursorMove(Param(0, 1), 0); break;
            case 'D': _emu.CursorMove(-Param(0, 1), 0); break;
            case 'E': _emu.CursorLineDown(Param(0, 1)); break;
            case 'F': _emu.CursorLineUp(Param(0, 1)); break;
            case 'G': _emu.CursorColumn(Param(0, 1) - 1); break;
            case 'd': _emu.CursorRow(Param(0, 1) - 1); break;
            case 'H':
            case 'f': _emu.CursorPosition(Param(0, 1) - 1, Param(1, 1) - 1); break;
            case 'J': _emu.ClearScreen(Param(0, 0)); break;
            case 'K': _emu.ClearLine(Param(0, 0)); break;
            case 'S': _emu.ScrollUp(Param(0, 1)); break;
            case 'T': _emu.ScrollDown(Param(0, 1)); break;
            case 'L': _emu.InsertLines(Param(0, 1)); break;
            case 'M': _emu.DeleteLines(Param(0, 1)); break;
            case 'P': _emu.DeleteChars(Param(0, 1)); break;
            case 'X': _emu.EraseChars(Param(0, 1)); break;
            case '@': _emu.InsertChars(Param(0, 1)); break;
            case 'm': _emu.SetSgr(_params); break;
            case 'r': _emu.SetScrollRegion(Param(0, 1) - 1, Param(1, 1)); break;
            case 's': _emu.SaveCursor(); break;
            case 'u': _emu.RestoreCursor(); break;
            case 'c': if (!_csiPrivate) _emu.Answer("\x1b[?1;2c"); break;
            case 'n': if (Param(0, 0) == 6) _emu.AnswerCursorPosition(); break;
            case 'h': _emu.SetMode(_csiPrivate, _params, true); break;
            case 'l': _emu.SetMode(_csiPrivate, _params, false); break;
            case 't': _emu.WindowOp(_params); break;
            default: break; // 未知序列忽略
        }
        _params.Clear();
    }

    private void ExecuteOsc()
    {
        _emu.OscReceived(_oscCommand, _oscBuf.ToString());
        _oscBuf.Clear();
        _oscCommand = -1;
        _oscInData = false;
    }

    private void HandleControl(char c)
    {
        switch (c)
        {
            case '\x07': _emu.RingBell(); break;
            case '\x08': _emu.Backspace(); break;
            case '\x09': _emu.Tab(); break;
            case '\x0A': case '\x0B': case '\x0C': _emu.LineFeed(); break;
            case '\x0D': _emu.CarriageReturn(); break;
            case '\x00': case '\x0E': case '\x0F': case '\x7F': break; // NUL / SO / SI / DEL 忽略
            case '\x1A': break; // SUB 忽略
            default: break;
        }
    }
}
