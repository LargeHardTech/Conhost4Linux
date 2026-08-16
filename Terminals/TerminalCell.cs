using System;

namespace conhost.Terminals;

/// <summary>
/// 终端屏幕上的一个单元格。
/// Char 为实际字符；Fg/Bg 为 ARGB 颜色，-1 表示使用主题默认色。
/// </summary>
public struct TerminalCell
{
    public char Char;
    /// <summary>前景色 ARGB，-1 = 主题默认前景色。</summary>
    public int Fg;
    /// <summary>背景色 ARGB，-1 = 主题默认背景色。</summary>
    public int Bg;

    public bool Bold;
    public bool Dim;
    public bool Italic;
    public bool Underline;
    public bool Reverse;
    public bool Blink;
    public bool Hidden;

    public static readonly TerminalCell Default = new() { Char = ' ', Fg = TerminalColor.Default, Bg = TerminalColor.Default };

    /// <summary>是否为"空白"单元格（用于判断行尾可裁剪）。</summary>
    public readonly bool IsBlank => Char == ' ' && !Underline && !Reverse && !Hidden;

    public TerminalCell WithChar(char c) => new()
    {
        Char = c, Fg = Fg, Bg = Bg, Bold = Bold, Dim = Dim, Italic = Italic,
        Underline = Underline, Reverse = Reverse, Blink = Blink, Hidden = Hidden,
    };

    public TerminalCell Clone() => new()
    {
        Char = Char, Fg = Fg, Bg = Bg, Bold = Bold, Dim = Dim, Italic = Italic,
        Underline = Underline, Reverse = Reverse, Blink = Blink, Hidden = Hidden,
    };

    public override readonly string ToString() => $"'{Char}' fg=0x{Fg:X8} bg=0x{Bg:X8}";
}
