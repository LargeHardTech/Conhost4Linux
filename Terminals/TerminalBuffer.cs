using System;
using System.Collections.Generic;

namespace conhost.Terminals;

/// <summary>
/// 终端屏幕缓冲：行 x 列单元格 + 滚动历史 + 光标 + 滚动区域。
/// 行数据全部用数组存储，滚动通过整行移动实现，性能可靠、无 GC 压力。
/// </summary>
public sealed class TerminalBuffer
{
    private TerminalCell[] _rows;
    private int _rowsCount;          // 实际行数（= Rows）
    private int _cols;

    /// <summary>滚动历史（每项一行）。最旧的在前。</summary>
    public readonly List<TerminalCell[]> Scrollback = new();

    /// <summary>滚动历史上限（行数），防止内存无限增长。</summary>
    public const int MaxScrollback = 5000;

    public int Cols => _cols;
    public int Rows => _rowsCount;

    public int CursorX { get; set; }
    public int CursorY { get; set; }

    /// <summary>滚动区域（含边界）。默认覆盖全屏。</summary>
    public int ScrollTop { get; set; }
    public int ScrollBottom { get; set; }

    /// <summary>视图偏移：0 = 跟随最新输出；&gt;0 = 向上查看滚动历史。</summary>
    public int ViewOffset { get; set; }

    /// <summary>自动换行（DECAWM）。默认开。</summary>
    public bool AutoWrap { get; set; } = true;

    /// <summary>是否处于 alt screen（切换时不共享 scrollback）。</summary>
    public bool IsAltScreen { get; private set; }

    public TerminalBuffer(int cols = 80, int rows = 24)
    {
        _cols = cols;
        _rowsCount = rows;
        _rows = new TerminalCell[rows * cols];
        ScrollTop = 0;
        ScrollBottom = rows - 1;
        ClearAll();
    }

    public void SetAltScreen(bool alt, TerminalBuffer main)
    {
        if (alt == IsAltScreen) return;
        IsAltScreen = alt;
        if (alt)
        {
            // 进入 alt screen：清空屏幕（历史保留在 main buffer）
            ClearAll();
            ViewOffset = 0;
        }
        else
        {
            // 离开 alt screen：拷贝回 main buffer 的屏幕内容与光标
            if (main != null)
            {
                CopyFrom(main);
                main.ViewOffset = 0;
            }
        }
    }

    private void CopyFrom(TerminalBuffer other)
    {
        Array.Clear(_rows, 0, _rows.Length);
        int copyRows = Math.Min(_rowsCount, other._rowsCount);
        for (int r = 0; r < copyRows; r++)
            Array.Copy(other._rows, r * _cols, _rows, r * _cols, _cols);
        CursorX = Math.Min(other.CursorX, _cols - 1);
        CursorY = Math.Min(other.CursorY, _rowsCount - 1);
    }

    /// <summary>按行列取单元格引用。</summary>
    public TerminalCell this[int row, int col]
    {
        get => _rows[row * _cols + col];
        set => _rows[row * _cols + col] = value;
    }

    /// <summary>取整行数组（只读语义）。</summary>
    public TerminalCell[] GetRowArray(int row)
    {
        var copy = new TerminalCell[_cols];
        Array.Copy(_rows, row * _cols, copy, 0, _cols);
        return copy;
    }

    public void ClearAll()
    {
        Array.Fill(_rows, TerminalCell.Default);
        CursorX = 0;
        CursorY = 0;
    }

    /// <summary>
    /// 调整行列数，尽量保留原有内容。
    /// </summary>
    public void Resize(int newCols, int newRows)
    {
        if (newCols < 2) newCols = 2;
        if (newRows < 1) newRows = 1;

        var old = _rows;
        int oldCols = _cols, oldRows = _rowsCount;

        var fresh = new TerminalCell[newRows * newCols];
        Array.Fill(fresh, TerminalCell.Default);

        int copyRows = Math.Min(oldRows, newRows);
        int copyCols = Math.Min(oldCols, newCols);
        for (int r = 0; r < copyRows; r++)
        {
            int srcBase = r * oldCols;
            int dstBase = r * newCols;
            for (int c = 0; c < copyCols; c++)
                fresh[dstBase + c] = old[srcBase + c];
        }

        _rows = fresh;
        _cols = newCols;
        _rowsCount = newRows;
        CursorX = Math.Clamp(CursorX, 0, newCols - 1);
        CursorY = Math.Clamp(CursorY, 0, newRows - 1);
        ScrollTop = 0;
        ScrollBottom = newRows - 1;

        // 行宽变化时修正滚动历史
        if (oldCols != newCols)
        {
            lock (Scrollback)
            {
                for (int i = 0; i < Scrollback.Count; i++)
                {
                    var line = Scrollback[i];
                    if (line.Length != newCols)
                    {
                        var nl = new TerminalCell[newCols];
                        Array.Fill(nl, TerminalCell.Default);
                        Array.Copy(line, 0, nl, 0, Math.Min(line.Length, newCols));
                        Scrollback[i] = nl;
                    }
                }
            }
        }
    }

    // ---------- 滚动 ----------

    /// <summary>滚动区域内向上滚 n 行（底部的 n 行清空）。全屏滚动时把滚出的行推入历史。</summary>
    public void ScrollUpInRegion(int n)
    {
        if (n <= 0) return;
        n = Math.Min(n, ScrollBottom - ScrollTop + 1);
        bool fullRegion = ScrollTop == 0 && ScrollBottom == _rowsCount - 1;

        for (int step = 0; step < n; step++)
        {
            if (fullRegion)
            {
                var popped = GetRowArray(ScrollTop);
                lock (Scrollback)
                {
                    Scrollback.Add(popped);
                    while (Scrollback.Count > MaxScrollback)
                        Scrollback.RemoveAt(0);
                }
            }
            for (int r = ScrollTop; r < ScrollBottom; r++)
            {
                Array.Copy(_rows, (r + 1) * _cols, _rows, r * _cols, _cols);
            }
            var empty = TerminalCell.Default;
            for (int c = 0; c < _cols; c++)
                _rows[ScrollBottom * _cols + c] = empty;
        }
    }

    /// <summary>滚动区域内向下滚 n 行（顶部的 n 行清空）。</summary>
    public void ScrollDownInRegion(int n)
    {
        if (n <= 0) return;
        n = Math.Min(n, ScrollBottom - ScrollTop + 1);
        for (int step = 0; step < n; step++)
        {
            for (int r = ScrollBottom; r > ScrollTop; r--)
            {
                Array.Copy(_rows, (r - 1) * _cols, _rows, r * _cols, _cols);
            }
            var empty = TerminalCell.Default;
            for (int c = 0; c < _cols; c++)
                _rows[ScrollTop * _cols + c] = empty;
        }
    }

    /// <summary>把给定行压入滚动历史（供全屏自动换行时调用）。</summary>
    private void PushToScrollback(TerminalCell[] line)
    {
        lock (Scrollback)
        {
            Scrollback.Add(line);
            while (Scrollback.Count > MaxScrollback)
                Scrollback.RemoveAt(0);
        }
    }

    // ---------- 光标 / 字符写入 ----------

    public void MoveCursorTo(int row, int col)
    {
        CursorY = Math.Clamp(row, 0, _rowsCount - 1);
        CursorX = Math.Clamp(col, 0, _cols - 1);
    }

    public void CarriageReturn() => CursorX = 0;

    public void LineFeed()
    {
        if (CursorY == ScrollBottom)
        {
            if (ScrollTop == 0 && ScrollBottom == _rowsCount - 1)
            {
                // 全屏：把最顶行移入历史再滚动
                var popped = GetRowArray(0);
                ScrollUpInRegionNoHistory(1);
                PushToScrollback(popped);
            }
            else
            {
                ScrollUpInRegionNoHistory(1);
            }
        }
        else
        {
            CursorY++;
        }
        CursorX = 0;
    }

    private void ScrollUpInRegionNoHistory(int n)
    {
        for (int step = 0; step < n; step++)
        {
            for (int r = ScrollTop; r < ScrollBottom; r++)
                Array.Copy(_rows, (r + 1) * _cols, _rows, r * _cols, _cols);
            var empty = TerminalCell.Default;
            for (int c = 0; c < _cols; c++)
                _rows[ScrollBottom * _cols + c] = empty;
        }
    }

    /// <summary>在光标处写一个字符（处理自动换行、宽字符占位）。</summary>
    public void PutChar(char c, TerminalCell style, out bool wrapped)
    {
        wrapped = false;
        int width = WideChar.CellWidth(c);

        if (CursorX + width > _cols)
        {
            if (AutoWrap)
            {
                // 折行：光标到下一行行首再写
                CursorX = 0;
                LineFeed();
                wrapped = true;
            }
            else
            {
                // 不自动换行：字符被截断，光标停在末尾
                if (CursorX >= _cols)
                    CursorX = _cols - 1;
            }
        }

        if (CursorX + width <= _cols)
        {
            _rows[CursorY * _cols + CursorX] = style.WithChar(c);
            if (width == 2 && CursorX + 1 < _cols)
            {
                // 宽字符的第二个占位格
                _rows[CursorY * _cols + CursorX + 1] = style.WithChar('\0');
            }
            CursorX += width;
        }
    }

    public void Backspace()
    {
        if (CursorX > 0) CursorX--;
    }

    public void Tab()
    {
        int next = ((CursorX / 8) + 1) * 8;
        CursorX = Math.Min(next, _cols - 1);
    }

    // ---------- 清屏 / 清行 ----------

    /// <summary>CSI J：清屏。mode 0=光标到末尾，1=开头到光标，2/3=全部（3 含历史）。</summary>
    public void ClearScreen(int mode)
    {
        switch (mode)
        {
            case 0: // 光标到屏幕末尾
                for (int c = CursorX; c < _cols; c++) _rows[CursorY * _cols + c] = TerminalCell.Default;
                for (int r = CursorY + 1; r < _rowsCount; r++)
                {
                    var empty = TerminalCell.Default;
                    for (int c = 0; c < _cols; c++) _rows[r * _cols + c] = empty;
                }
                break;
            case 1: // 开头到光标
                for (int c = 0; c <= CursorX; c++) _rows[CursorY * _cols + c] = TerminalCell.Default;
                for (int r = 0; r < CursorY; r++)
                {
                    var empty = TerminalCell.Default;
                    for (int c = 0; c < _cols; c++) _rows[r * _cols + c] = empty;
                }
                break;
            case 2:
            case 3:
                ClearAll();
                if (mode == 3) lock (Scrollback) Scrollback.Clear();
                break;
        }
    }

    /// <summary>CSI K：清行。mode 0=光标到行尾，1=行首到光标，2=整行。</summary>
    public void ClearLine(int mode)
    {
        int y = CursorY;
        switch (mode)
        {
            case 0:
                for (int c = CursorX; c < _cols; c++) _rows[y * _cols + c] = TerminalCell.Default;
                break;
            case 1:
                for (int c = 0; c <= CursorX; c++) _rows[y * _cols + c] = TerminalCell.Default;
                break;
            case 2:
                var empty = TerminalCell.Default;
                for (int c = 0; c < _cols; c++) _rows[y * _cols + c] = empty;
                break;
        }
    }

    // ---------- 插入 / 删除 ----------

    /// <summary>CSI L：在光标行上方插入 n 个空行（滚动区域底部滚出）。</summary>
    public void InsertLines(int n)
    {
        if (CursorY < ScrollTop || CursorY > ScrollBottom) return;
        int regionBottom = ScrollBottom;
        n = Math.Min(n, regionBottom - CursorY + 1);
        for (int step = 0; step < n; step++)
        {
            for (int r = regionBottom; r > CursorY; r--)
                Array.Copy(_rows, (r - 1) * _cols, _rows, r * _cols, _cols);
            var empty = TerminalCell.Default;
            for (int c = 0; c < _cols; c++) _rows[CursorY * _cols + c] = empty;
        }
    }

    /// <summary>CSI M：删除光标行，下方行上移，底部补空行。</summary>
    public void DeleteLines(int n)
    {
        if (CursorY < ScrollTop || CursorY > ScrollBottom) return;
        int regionBottom = ScrollBottom;
        n = Math.Min(n, regionBottom - CursorY + 1);
        for (int step = 0; step < n; step++)
        {
            for (int r = CursorY; r < regionBottom; r++)
                Array.Copy(_rows, (r + 1) * _cols, _rows, r * _cols, _cols);
            var empty = TerminalCell.Default;
            for (int c = 0; c < _cols; c++) _rows[regionBottom * _cols + c] = empty;
        }
    }

    /// <summary>CSI P：删除光标右侧 n 个字符（行尾补空格）。</summary>
    public void DeleteChars(int n)
    {
        n = Math.Min(n, _cols - CursorX);
        int rowBase = CursorY * _cols;
        Array.Copy(_rows, rowBase + CursorX + n, _rows, rowBase + CursorX, _cols - CursorX - n);
        for (int c = _cols - n; c < _cols; c++) _rows[rowBase + c] = TerminalCell.Default;
    }

    /// <summary>CSI X：擦除光标右侧 n 个字符。</summary>
    public void EraseChars(int n)
    {
        n = Math.Min(n, _cols - CursorX);
        int rowBase = CursorY * _cols;
        var empty = TerminalCell.Default;
        for (int i = 0; i < n; i++) _rows[rowBase + CursorX + i] = empty;
    }

    /// <summary>CSI @：在光标处插入 n 个空字符（行尾丢弃）。</summary>
    public void InsertChars(int n)
    {
        n = Math.Min(n, _cols - CursorX);
        int rowBase = CursorY * _cols;
        Array.Copy(_rows, rowBase + CursorX, _rows, rowBase + CursorX + n, _cols - CursorX - n);
        var empty = TerminalCell.Default;
        for (int i = 0; i < n; i++) _rows[rowBase + CursorX + i] = empty;
    }

    // ---------- 视图 ----------

    /// <summary>
    /// 视图总高度 = 历史行数 + 屏幕行数。用于滚动条计算。
    /// </summary>
    public int ViewTotalLines => Scrollback.Count + _rowsCount;

    /// <summary>
    /// 取视图位置对应的"逻辑行"内容。
    /// index 0 = 视图最顶行（可能是历史），越靠后越接近屏幕底部。
    /// 返回 null 表示该逻辑行不存在（空白）。
    /// </summary>
    public TerminalCell[]? GetViewLine(int index)
    {
        int viewTop = Scrollback.Count - ViewOffset;
        int logical = viewTop + index;
        if (logical < 0 || logical >= Scrollback.Count + _rowsCount) return null;
        if (logical < Scrollback.Count)
        {
            lock (Scrollback)
            {
                // 后台线程可能刚 RemoveAt，重新校验
                if (logical >= Scrollback.Count) return null;
                return Scrollback[logical];
            }
        }
        int screenRow = logical - Scrollback.Count;
        return GetRowArray(screenRow);
    }

    /// <summary>视图是否在底部（跟随输出）。</summary>
    public bool IsViewAtBottom => ViewOffset == 0;
}
