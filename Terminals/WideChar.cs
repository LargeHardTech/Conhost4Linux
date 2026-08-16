namespace conhost.Terminals;

/// <summary>
/// 宽字符（East Asian Wide/Fullwidth）判断，用于终端里中文、日文、韩文、全角符号占 2 列的渲染与定位。
/// </summary>
public static class WideChar
{
    public static bool IsWide(char c)
    {
        int cp = c;
        return (cp >= 0x1100 && cp <= 0x115F)        // Hangul Jamo
            || (cp >= 0x2E80 && cp <= 0x303E)        // CJK Radicals .. CJK Symbols
            || (cp >= 0x3041 && cp <= 0x33FF)        // Hiragana .. CJK Compatibility
            || (cp >= 0x3400 && cp <= 0x4DBF)        // CJK Ext A
            || (cp >= 0x4E00 && cp <= 0x9FFF)        // CJK Unified
            || (cp >= 0xA000 && cp <= 0xA4CF)        // Yi
            || (cp >= 0xAC00 && cp <= 0xD7A3)        // Hangul Syllables
            || (cp >= 0xF900 && cp <= 0xFAFF)        // CJK Compatibility Ideographs
            || (cp >= 0xFE30 && cp <= 0xFE4F)        // CJK Compatibility Forms
            || (cp >= 0xFF00 && cp <= 0xFF60)        // Fullwidth Forms
            || (cp >= 0xFFE0 && cp <= 0xFFE6)
            || (cp >= 0x1F300 && cp <= 0x1F64F)      // Emoji
            || (cp >= 0x1F900 && cp <= 0x1F9FF)
            || (cp >= 0x20000 && cp <= 0x2FFFD)      // CJK Ext B+ / Supplement
            || (cp >= 0x30000 && cp <= 0x3FFFD);
    }

    /// <summary>字符在终端中占用的列数（1 或 2）。</summary>
    public static int CellWidth(char c)
    {
        if (c == '\0') return 1;
        return IsWide(c) ? 2 : 1;
    }
}
