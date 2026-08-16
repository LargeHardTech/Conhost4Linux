using System;

namespace conhost.Terminals;

/// <summary>
/// 终端颜色工具：conhost 经典 16 色调色板、xterm 256 色调色板、truecolor 支持。
/// 颜色统一用 int (ARGB) 表示，-1 表示"默认色"（由当前主题决定）。
/// </summary>
public static class TerminalColor
{
    /// <summary>默认前景色标记（渲染时用主题默认前景色）。</summary>
    public const int Default = -1;

    /// <summary>conhost 经典 16 色调色板（暗色 0-7，亮色 8-15）。</summary>
    public static readonly int[] Palette16 =
    {
        Rgb(0, 0, 0),        // 0  Black
        Rgb(128, 0, 0),      // 1  DarkRed
        Rgb(0, 128, 0),      // 2  DarkGreen
        Rgb(128, 128, 0),    // 3  DarkYellow
        Rgb(0, 0, 128),      // 4  DarkBlue
        Rgb(128, 0, 128),    // 5  DarkMagenta
        Rgb(0, 128, 128),    // 6  DarkCyan
        Rgb(192, 192, 192),  // 7  Gray
        Rgb(128, 128, 128),  // 8  DarkGray
        Rgb(255, 0, 0),      // 9  Red
        Rgb(0, 255, 0),      // 10 Green
        Rgb(255, 255, 0),    // 11 Yellow
        Rgb(0, 0, 255),      // 12 Blue
        Rgb(255, 0, 255),    // 13 Magenta
        Rgb(0, 255, 255),    // 14 Cyan
        Rgb(255, 255, 255),  // 15 White
    };

    /// <summary>xterm 256 色调色板（16 + 6x6x6 立方体 + 24 级灰度）。</summary>
    public static readonly int[] Palette256 = BuildPalette256();

    /// <summary>把 ARGB 打包成 int。</summary>
    public static int Rgb(byte r, byte g, byte b) => unchecked((int)0xFF000000 | (r << 16) | (g << 8) | b);

    public static byte R(int argb) => (byte)(argb >> 16);
    public static byte G(int argb) => (byte)(argb >> 8);
    public static byte B(int argb) => (byte)argb;

    /// <summary>按 ANSI 颜色号（0-255）取颜色。</summary>
    public static int FromIndex(int index)
    {
        if (index < 0) return Default;
        if (index < 16) return Palette16[index];
        if (index < 256) return Palette256[index];
        return Default;
    }

    private static int[] BuildPalette256()
    {
        var table = new int[256];
        // 0-15 与 16 色板一致
        Array.Copy(Palette16, table, 16);
        // 16-231: 6x6x6 立方体
        int[] levels = { 0, 95, 135, 175, 215, 255 };
        int idx = 16;
        for (int r = 0; r < 6; r++)
            for (int g = 0; g < 6; g++)
                for (int b = 0; b < 6; b++)
                    table[idx++] = Rgb((byte)levels[r], (byte)levels[g], (byte)levels[b]);
        // 232-255: 灰度
        for (int i = 0; i < 24; i++)
        {
            int v = 8 + i * 10;
            table[232 + i] = Rgb((byte)v, (byte)v, (byte)v);
        }
        return table;
    }

    /// <summary>简单混合两种颜色（用于反色/隐藏等）。</summary>
    public static int Blend(int a, int b, double ratio)
    {
        if (a == Default) a = Rgb(204, 204, 204);
        if (b == Default) b = Rgb(12, 12, 12);
        int r = (int)(R(a) * (1 - ratio) + R(b) * ratio);
        int g = (int)(G(a) * (1 - ratio) + G(b) * ratio);
        int bl = (int)(B(a) * (1 - ratio) + B(b) * ratio);
        return Rgb((byte)Math.Clamp(r, 0, 255), (byte)Math.Clamp(g, 0, 255), (byte)Math.Clamp(bl, 0, 255));
    }
}
