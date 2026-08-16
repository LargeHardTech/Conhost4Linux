using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using conhost.Models;
using conhost.Terminals;

namespace conhost.Controls;

/// <summary>
/// 终端渲染控件：把 TerminalEmulator 的屏幕缓冲绘制成 conhost 风格的字符网格，
/// 同时负责键盘映射、鼠标选择、滚轮滚动、复制粘贴。
/// </summary>
public sealed class TerminalControl : Control
{
    private TerminalEmulator? _emulator;
    private TerminalTheme _theme = new();

    // 字体与度量
    private double _cellWidth = 8;
    private double _cellHeight = 16;
    private double _baselineOffset = 12;   // 文字基线在 cell 内的固定 y（所有行对齐用）
    private Typeface _typefaceNormal = new(FontFamily.Default, FontStyle.Normal, FontWeight.Normal);
    private Typeface _typefaceBold = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
    private Typeface _typefaceItalic = new(FontFamily.Default, FontStyle.Italic, FontWeight.Normal);
    private Typeface _typefaceBoldItalic = new(FontFamily.Default, FontStyle.Italic, FontWeight.Bold);

    // 光标闪烁
    private bool _cursorOn = true;
    private DispatcherTimer? _cursorTimer;

    // 选择
    private (int Row, int Col)? _selectStart;
    private (int Row, int Col)? _selectEnd;
    private bool _dragging;

    // 布局防抖
    private int _lastLayoutCols = -1;
    private int _lastLayoutRows = -1;

    // FormattedText 缓存
    private readonly Dictionary<string, FormattedText> _layoutCache = new();
    private const int CacheLimit = 600;

    public TerminalEmulator? Emulator
    {
        get => _emulator;
        set
        {
            if (_emulator != null)
            {
                _emulator.ContentsChanged -= OnContentsChanged;
                _emulator.Bell -= OnBell;
            }
            _emulator = value;
            if (_emulator != null)
            {
                _emulator.ContentsChanged += OnContentsChanged;
                _emulator.Bell += OnBell;
                _cursorTimer ??= StartCursorTimer();
                InvalidateVisual();
            }
        }
    }

    public TerminalTheme TermConfig
    {
        get => _theme;
        set
        {
            _theme = value;
            BuildFonts();
            _layoutCache.Clear();               // 字体变了，旧缓存作废
            _lastLayoutCols = -1;               // 强制按新字体重新计算行列
            _lastLayoutRows = -1;
            EnsureLayout(Bounds.Size);          // 立即用新格子尺寸重排（并通知 PTY resize）
            InvalidateVisual();
        }
    }

    /// <summary>请求调整 PTY 尺寸（由外部订阅，通常指到 PtySession）。</summary>
    public event Action<int, int>? ResizeRequested;

    /// <summary>滚动偏移变化（供滚动条同步）。</summary>
    public event Action? ScrollChanged;

    /// <summary>复制事件（有选中文本时）。</summary>
    public event Action<string>? CopyRequested;

    public TerminalControl()
    {
        ClipToBounds = true;
        Focusable = true;
        BuildFonts();
        LayoutUpdated += (_, _) => EnsureLayout(Bounds.Size);
        GotFocus += (_, _) => { _cursorOn = true; InvalidateVisual(); };
        LostFocus += (_, _) => { _cursorOn = false; InvalidateVisual(); };
    }

    private DispatcherTimer StartCursorTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(530) };
        timer.Tick += (_, _) =>
        {
            _cursorOn = !_cursorOn;
            InvalidateVisual();
        };
        timer.Start();
        return timer;
    }

    private void BuildFonts()
    {
        var fam = new FontFamily(_theme.FontFamily);
        _typefaceNormal = new Typeface(fam, FontStyle.Normal, FontWeight.Normal);
        _typefaceBold = new Typeface(fam, FontStyle.Normal, FontWeight.Bold);
        _typefaceItalic = new Typeface(fam, FontStyle.Italic, FontWeight.Normal);
        _typefaceBoldItalic = new Typeface(fam, FontStyle.Italic, FontWeight.Bold);

        // 等宽检测：终端必须等宽，否则字符网格对齐失效，
        // 选中高亮的白色矩形（按 cell 数算）与文字实际宽度不一致，出现「白块比字长」。
        double wM = MeasureChar(_typefaceNormal, 'M');
        double wi = MeasureChar(_typefaceNormal, 'i');
        double wW = MeasureChar(_typefaceNormal, 'W');
        if (Math.Abs(wM - wi) > 0.5 || Math.Abs(wM - wW) > 0.5)
        {
            // 字体缺失导致 fallback 成比例字体，或用户选了非等宽字体 → 回退到系统等宽字体仅用于渲染，
            // 不写回 _theme.FontFamily（不破坏用户选择，配置里仍记用户选的字体）
            string mono = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "Consolas" : "DejaVu Sans Mono";
            var monoFam = new FontFamily(mono);
            _typefaceNormal = new Typeface(monoFam, FontStyle.Normal, FontWeight.Normal);
            _typefaceBold = new Typeface(monoFam, FontStyle.Normal, FontWeight.Bold);
            _typefaceItalic = new Typeface(monoFam, FontStyle.Italic, FontWeight.Normal);
            _typefaceBoldItalic = new Typeface(monoFam, FontStyle.Italic, FontWeight.Bold);
            wM = MeasureChar(_typefaceNormal, 'M');
        }

        _cellWidth = Math.Max(wM, 4);
        // cell 高度用固定比例（1.4 倍字号）：中文字体 fallback 的 line-height 比英文大，
        // 用 'M' 测的高度装不下中文会溢出。基线统一放 75% 处，含/不含中文的行基线一致。
        _cellHeight = Math.Max(_theme.FontSize * 1.4, 8);
        _baselineOffset = _cellHeight * 0.75;
    }

    private double MeasureChar(Typeface tf, char c)
    {
        var ft = new FormattedText(c.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            tf, _theme.FontSize, Brushes.White);
        return ft.Width;
    }

    /// <summary>
    /// 按基线对齐绘制文本：用 layout.Baseline 反推 origin，使含中文（大 ascent）与纯英文
    /// （小 ascent）的行基线都落在 cell 内同一固定位置，避免混排行整体下移。
    /// </summary>
    private void DrawTextAt(DrawingContext context, FormattedText layout, double x, double cellTopY)
    {
        double originY = cellTopY + _baselineOffset - layout.Baseline;
        context.DrawText(layout, new Point(x, originY));
    }

    /// <summary>
    /// 绘制一段样式一致的文本：宽字符（中文等）单独缩放渲染强制占 2 cell，
    /// 其余连续字符 run 整段渲染，保证混排时字符位置严格对齐 cell 网格。
    /// </summary>
    private void DrawSegmentText(DrawingContext context, TerminalCell[] line, int start, int end, double y, bool bold, bool italic, IBrush fg)
    {
        int i = start;
        int runStart = start;
        while (i < end)
        {
            char ch = line[i].Char;
            if (ch == '\0')
            {
                if (runStart < i) DrawTextRun(context, line, runStart, i, y, bold, italic, fg);
                i++;
                runStart = i;
                continue;
            }
            if (WideChar.IsWide(ch))
            {
                if (runStart < i) DrawTextRun(context, line, runStart, i, y, bold, italic, fg);
                DrawWideChar(context, ch, i, y, bold, italic, fg);
                i += 2; // 宽字符 + 占位格
                runStart = i;
                continue;
            }
            i++;
        }
        if (runStart < end) DrawTextRun(context, line, runStart, end, y, bold, italic, fg);
    }

    /// <summary>绘制一段纯窄字符 run（不含宽字符，可能含空格）。</summary>
    private void DrawTextRun(DrawingContext context, TerminalCell[] line, int start, int end, double y, bool bold, bool italic, IBrush fg)
    {
        var sb = new StringBuilder(end - start);
        for (int i = start; i < end; i++)
        {
            char ch = line[i].Char;
            if (ch != '\0') sb.Append(ch);
        }
        if (sb.Length > 0)
        {
            var layout = GetLayout(sb.ToString(), bold, italic, fg);
            DrawTextAt(context, layout, start * _cellWidth, y);
        }
    }

    /// <summary>
    /// 绘制单个宽字符，水平缩放到精确 2 cell 宽（中文字体 advance 通常 ≈ fontSize，
    /// 而 2×英文 cell ≠ 该值，不缩放会导致后面字符错位累积）。
    /// </summary>
    private void DrawWideChar(DrawingContext context, char ch, int colIndex, double y, bool bold, bool italic, IBrush fg)
    {
        var layout = GetLayout(ch.ToString(), bold, italic, fg);
        double targetW = 2 * _cellWidth;
        double actualW = layout.Width;
        double x = colIndex * _cellWidth;
        double originY = y + _baselineOffset - layout.Baseline;

        if (Math.Abs(actualW - targetW) < 0.5)
        {
            context.DrawText(layout, new Point(x, originY));
        }
        else
        {
            double sx = targetW / actualW;
            using (context.PushTransform(Matrix.CreateScale(sx, 1.0)))
            {
                context.DrawText(layout, new Point(x / sx, originY));
            }
        }
    }

    private void OnContentsChanged()
    {
        // PTY 读线程在后台触发，必须封送到 UI 线程再重绘
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(InvalidateVisual);
            return;
        }
        InvalidateVisual();
    }

    private void OnBell()
    {
        // conhost 的提示音：简单闪烁一下（不吵人就不发声）
    }

    // ---------- 布局：字符区行列 ----------

    protected override Size MeasureOverride(Size availableSize) => availableSize;

    private void EnsureLayout(Size size)
    {
        if (_emulator == null || size.Width < _cellWidth || size.Height < _cellHeight) return;
        int cols = Math.Max(2, (int)(size.Width / _cellWidth));
        int rows = Math.Max(1, (int)(size.Height / _cellHeight));
        if (cols != _lastLayoutCols || rows != _lastLayoutRows)
        {
            _lastLayoutCols = cols;
            _lastLayoutRows = rows;
            if (cols != _emulator.Cols || rows != _emulator.Rows)
            {
                _emulator.Resize(cols, rows);
                ResizeRequested?.Invoke(cols, rows);
            }
            ScrollChanged?.Invoke();
        }
    }

    // ---------- 渲染 ----------

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (_emulator == null) return;

        var buffer = _emulator.Active;
        int cols = _emulator.Cols;
        int rows = _emulator.Rows;

        // 默认背景
        var defBg = _theme.DefaultBgColor;
        var defFg = _theme.DefaultFgColor;
        context.FillRectangle(defBg, new Rect(0, 0, Bounds.Width, Bounds.Height));

        int viewTop = buffer.Scrollback.Count - buffer.ViewOffset;
        int visRows = Math.Min(rows, buffer.ViewTotalLines);

        for (int r = 0; r < visRows; r++)
        {
            var line = buffer.GetViewLine(r);
            if (line == null)
            {
                context.FillRectangle(defBg, new Rect(0, r * _cellHeight, Bounds.Width, _cellHeight));
                continue;
            }
            RenderLine(context, line, r, defFg, defBg, viewTop);
        }
        // 屏幕行数少于可视区时补空行
        for (int r = visRows; r < rows; r++)
        {
            context.FillRectangle(defBg, new Rect(0, r * _cellHeight, Bounds.Width, _cellHeight));
        }

        // 选择叠加层
        RenderSelection(context, buffer, viewTop);

        // 光标
        if (_cursorOn && _emulator.CursorVisible && buffer.ViewOffset == 0)
        {
            RenderCursor(context, buffer, defFg, defBg);
        }
    }

    private void RenderLine(DrawingContext context, TerminalCell[] line, int row, IBrush defFg, IBrush defBg, int viewTop)
    {
        int cols = _emulator!.Cols;
        double y = row * _cellHeight;

        int col = 0;
        while (col < cols)
        {
            var cell = line[col];
            if (cell.Char == '\0') { col++; continue; }

            // 解析样式
            var (fg, bg, bold, italic, underline) = ResolveCellStyle(cell, defFg, defBg);

            // 找到相同样式的连续段
            int end = col + 1;
            while (end < cols)
            {
                var c2 = line[end];
                if (c2.Char == '\0') { end++; continue; }
                var (f2, b2, bold2, it2, ul2) = ResolveCellStyle(c2, defFg, defBg);
                if (f2 == fg && b2 == bg && bold2 == bold && it2 == italic && ul2 == underline) end++;
                else break;
            }

            double segWidth = (end - col) * _cellWidth;
            context.FillRectangle(bg, new Rect(col * _cellWidth, y, segWidth, _cellHeight));

            // 段内绘制：宽字符（中文等）单独缩放渲染强制占 2 cell，
            // 英文/数字 run 整段渲染，保证混排时字符位置严格对齐 cell 网格
            DrawSegmentText(context, line, col, end, y, bold, italic, fg);

            if (underline)
            {
                context.DrawLine(new Pen(fg, 1), new Point(col * _cellWidth, y + _cellHeight - 1.5), new Point(col * _cellWidth + segWidth, y + _cellHeight - 1.5));
            }

            col = end;
        }
    }

    /// <summary>解析 cell 的最终前景/背景/样式（处理默认色、反色、隐藏）。</summary>
    private (IBrush fg, IBrush bg, bool bold, bool italic, bool underline) ResolveCellStyle(TerminalCell cell, IBrush defFg, IBrush defBg)
    {
        IBrush fg = cell.Fg == TerminalColor.Default ? defFg : BrushFor(cell.Fg);
        IBrush bg = cell.Bg == TerminalColor.Default ? defBg : BrushFor(cell.Bg);
        if (cell.Reverse) (fg, bg) = (bg, fg);
        if (cell.Hidden) fg = bg;
        if (cell.Dim && !cell.Bold)
        {
            fg = DimBrush(fg);
        }
        return (fg, bg, cell.Bold, cell.Italic, cell.Underline);
    }

    private static readonly Dictionary<int, IBrush> _brushCache = new();

    private static IBrush BrushFor(int argb)
    {
        if (_brushCache.TryGetValue(argb, out var b)) return b;
        var color = Color.FromUInt32(unchecked((uint)argb));
        b = new SolidColorBrush(color);
        if (_brushCache.Count > 1024) _brushCache.Clear();
        _brushCache[argb] = b;
        return b;
    }

    private IBrush DimBrush(IBrush b)
    {
        if (b is not SolidColorBrush s) return b;
        var c = s.Color;
        var dim = Color.FromRgb((byte)(c.R / 2), (byte)(c.G / 2), (byte)(c.B / 2));
        return new SolidColorBrush(dim);
    }

    private FormattedText GetLayout(string text, bool bold, bool italic, IBrush fg)
    {
        string key = (bold ? "B" : "b") + (italic ? "I" : "i") + "|" + text + "|" + ((SolidColorBrush)fg).Color.ToUInt32();
        if (_layoutCache.TryGetValue(key, out var layout)) return layout;
        var tf = bold ? (italic ? _typefaceBoldItalic : _typefaceBold)
                      : (italic ? _typefaceItalic : _typefaceNormal);
        layout = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            tf, _theme.FontSize, fg);
        if (_layoutCache.Count >= CacheLimit) _layoutCache.Clear();
        _layoutCache[key] = layout;
        return layout;
    }

    private void RenderCursor(DrawingContext context, TerminalBuffer buffer, IBrush defFg, IBrush defBg)
    {
        int x = buffer.CursorX;
        int y = buffer.CursorY;
        var cell = buffer[y, x];
        var (fg, bg, _, _, _) = ResolveCellStyle(cell, defFg, defBg);

        double rectX = x * _cellWidth;
        double rectY = y * _cellHeight;

        // 光标块：背景色 = 前景色，文字反色
        context.FillRectangle(fg, new Rect(rectX, rectY, _cellWidth, _cellHeight));
        if (cell.Char != ' ' && cell.Char != '\0')
        {
            var layout = GetLayout(cell.Char.ToString(), false, false, bg);
            DrawTextAt(context, layout, rectX, rectY);
        }
    }

    // ---------- 选择 ----------

    private void RenderSelection(DrawingContext context, TerminalBuffer buffer, int viewTop)
    {
        if (_selectStart is not { } s || _selectEnd is not { } e) return;
        var (sr, sc) = s;
        var (er, ec) = e;
        if (sr > er || (sr == er && sc > ec)) (sr, sc, er, ec) = (er, ec, sr, sc);

        int rows = _emulator!.Rows;
        int cols = _emulator.Cols;
        var selBg = new SolidColorBrush(Color.FromRgb(255, 255, 255));  // conhost 选择：白底
        var selFg = new SolidColorBrush(Color.FromRgb(0, 0, 0));

        for (int r = 0; r < rows; r++)
        {
            int logicalRow = viewTop + r;
            if (logicalRow < sr || logicalRow > er) continue;

            int cStart = logicalRow == sr ? sc : 0;
            int cEnd = logicalRow == er ? ec : cols - 1;
            if (cEnd < cStart) cEnd = cStart;
            cEnd = Math.Min(cEnd, cols - 1); // 防御：选择端点越界

            var line = buffer.GetViewLine(r);
            if (line == null) continue;

            double y = r * _cellHeight;

            // 先画整段连续矩形（合并成一块，避免逐格之间的亚像素缝隙）
            context.FillRectangle(selBg,
                new Rect(cStart * _cellWidth, y, (cEnd - cStart + 1) * _cellWidth, _cellHeight));

            // 再画文字：复用宽字符缩放逻辑，保证中文占位与白色矩形严格对齐
            var firstCell = line[cStart];
            DrawSegmentText(context, line, cStart, cEnd + 1, y, firstCell.Bold, firstCell.Italic, selFg);
        }
    }

    /// <summary>把选中区域转成纯文本（供复制）。</summary>
    public string GetSelectedText()
    {
        if (_emulator == null || _selectStart is not { } s || _selectEnd is not { } e) return "";
        var buffer = _emulator.Active;
        var (sr, sc) = s;
        var (er, ec) = e;
        if (sr > er || (sr == er && sc > ec)) (sr, sc, er, ec) = (er, ec, sr, sc);

        var sb = new StringBuilder();
        for (int logical = sr; logical <= er; logical++)
        {
            int viewIndex = logical - (buffer.Scrollback.Count - buffer.ViewOffset);
            var line = viewIndex >= 0 && viewIndex < buffer.Rows ? buffer.GetViewLine(viewIndex) : null;
            if (line == null)
            {
                if (logical < er) sb.Append('\n');
                continue;
            }
            int cStart = logical == sr ? sc : 0;
            int cEnd = logical == er ? ec : _emulator.Cols - 1;
            cEnd = Math.Min(cEnd, _emulator.Cols - 1); // 防御：端点越界
            for (int c = cStart; c <= cEnd; c++)
            {
                var ch = line[c].Char;
                if (ch != '\0') sb.Append(ch);
            }
            if (logical < er) sb.Append('\n');
        }
        return sb.ToString();
    }

    public void SelectAll()
    {
        if (_emulator == null) return;
        var buffer = _emulator.Active;
        int total = buffer.ViewTotalLines;
        _selectStart = (0, 0);
        _selectEnd = (total - 1, _emulator.Cols - 1);
        InvalidateVisual();
    }

    public void ClearSelection()
    {
        _selectStart = null;
        _selectEnd = null;
        InvalidateVisual();
    }

    // ---------- 滚动 ----------

    /// <summary>滚动历史视图（正数向上）。</summary>
    public void ScrollView(int deltaLines)
    {
        _emulator?.ScrollView(deltaLines);
        ScrollChanged?.Invoke();
    }

    public void ScrollToBottom()
    {
        if (_emulator == null) return;
        _emulator.Active.ViewOffset = 0;
        InvalidateVisual();
        ScrollChanged?.Invoke();
    }

    // ---------- 输入 ----------

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsLeftButtonPressed)
        {
            var (row, col) = PointToCell(e.GetPosition(this));
            if (row >= 0 && col >= 0)
            {
                _selectStart = (row, col);
                _selectEnd = (row, col);
                _dragging = true;
                e.Pointer.Capture(this);
                InvalidateVisual();
            }
            e.Handled = true;
        }
        else if (props.IsRightButtonPressed)
        {
            // 右键粘贴（conhost 快速编辑行为）
            PasteAsync();
            e.Handled = true;
        }
        else if (props.IsMiddleButtonPressed)
        {
            // 中键粘贴（Linux 传统）
            PasteAsync();
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging || _selectStart is not { } s) return;
        var (row, col) = PointToCell(e.GetPosition(this));
        if (row >= 0 && col >= 0)
        {
            _selectEnd = (row, col);
            InvalidateVisual();
        }
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging)
        {
            _dragging = false;
            e.Pointer.Capture(null);
            // conhost 拖选结束自动复制到剪贴板
            var text = GetSelectedText();
            if (!string.IsNullOrEmpty(text))
                CopyRequested?.Invoke(text);
            e.Handled = true;
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_emulator == null) return;
        int lines = -(int)Math.Round(e.Delta.Y * 3);
        var buffer = _emulator.Active;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            lines *= 5;
        }
        if (lines != 0)
        {
            int newOffset = Math.Clamp(buffer.ViewOffset - lines, 0, buffer.Scrollback.Count);
            buffer.ViewOffset = newOffset;
            InvalidateVisual();
            ScrollChanged?.Invoke();
        }
        e.Handled = true;
    }

    private (int row, int col) PointToCell(Point p)
    {
        if (_emulator == null) return (-1, -1);
        var buffer = _emulator.Active;
        int col = (int)(p.X / _cellWidth);
        int row = (int)(p.Y / _cellHeight);
        // 鼠标可能落在字符区外（最右/最下边缘），clamp 防止越界
        col = Math.Clamp(col, 0, _emulator.Cols - 1);
        row = Math.Clamp(row, 0, _emulator.Rows - 1);
        int viewTop = buffer.Scrollback.Count - buffer.ViewOffset;
        return (viewTop + row, col);
    }

    public async void PasteAsync()
    {
        if (Emulator == null) return;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard == null) return;
        var text = await clipboard.TryGetTextAsync();
        if (string.IsNullOrEmpty(text)) return;
        if (HasSelection()) ClearSelection(); // 粘贴前清除选择高亮
        // 粘贴文本写入 PTY（UTF-8），换行转 \r
        var bytes = new List<byte>();
        foreach (char c in text)
        {
            if (c == '\n') bytes.Add(0x0D);
            else
            {
                var b = Encoding.UTF8.GetBytes(c.ToString());
                bytes.AddRange(b);
            }
        }
        PasteRequested?.Invoke(bytes.ToArray());
    }

    /// <summary>粘贴字节请求（由外部桥接到 PtySession.Write）。</summary>
    public event Action<byte[]>? PasteRequested;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_emulator == null) return;

        var key = e.Key;
        var mods = e.KeyModifiers;
        bool ctrl = mods.HasFlag(KeyModifiers.Control);
        bool alt = mods.HasFlag(KeyModifiers.Alt);
        bool shift = mods.HasFlag(KeyModifiers.Shift);

        // 复制：Ctrl+C 且有选中
        if (ctrl && key == Key.C && HasSelection())
        {
            CopyRequested?.Invoke(GetSelectedText());
            e.Handled = true;
            return;
        }
        // 全选交给终端（Linux 行为，Ctrl+A = 行首）
        if (ctrl && key == Key.V)
        {
            PasteAsync();
            e.Handled = true;
            return;
        }
        // 滚轮式滚动：PgUp/PgDn 转义（不滚历史，bash 里是历史浏览）
        if (key == Key.PageUp && !ctrl)
        {
            ScrollView(10);
            e.Handled = true;
            return;
        }
        if (key == Key.PageDown && !ctrl)
        {
            ScrollView(-10);
            e.Handled = true;
            return;
        }
        // 历史底部快捷键
        if (key == Key.End && ctrl && !shift)
        {
            ScrollToBottom();
            e.Handled = true;
            return;
        }
        if (key == Key.Home && ctrl && !shift)
        {
            var buffer = _emulator.Active;
            buffer.ViewOffset = buffer.Scrollback.Count;
            InvalidateVisual();
            ScrollChanged?.Invoke();
            e.Handled = true;
            return;
        }

        string? seq = KeyToSequence(key, ctrl, alt, shift);
        if (seq != null)
        {
            SendBytes(seq);
            e.Handled = true;
        }
        // 否则不处理，等 OnTextInput 拿字符
    }

    private bool HasSelection() => _selectStart != null && _selectEnd != null;

    private void SendBytes(string s)
    {
        if (_emulator == null) return;
        if (HasSelection()) ClearSelection(); // 开始输入时清除选择高亮
        var bytes = Encoding.UTF8.GetBytes(s);
        PasteRequested?.Invoke(bytes); // 复用同一通道写入 PTY
    }

    /// <summary>xterm 按键映射。</summary>
    private static string? KeyToSequence(Key key, bool ctrl, bool alt, bool shift)
    {
        string? s = null;
        switch (key)
        {
            case Key.Enter: s = "\r"; break;
            case Key.Back: s = ctrl ? "\b" : "\x7f"; break;
            case Key.Tab: s = shift ? "\x1b[Z" : "\t"; break;
            case Key.Escape: s = "\x1b"; break;
            case Key.Up: s = "\x1b[A"; break;
            case Key.Down: s = "\x1b[B"; break;
            case Key.Right: s = "\x1b[C"; break;
            case Key.Left: s = "\x1b[D"; break;
            case Key.Home: s = "\x1b[H"; break;
            case Key.End: s = "\x1b[F"; break;
            case Key.Insert: s = "\x1b[2~"; break;
            case Key.Delete: s = "\x1b[3~"; break;
            case Key.PageUp: s = "\x1b[5~"; break;
            case Key.PageDown: s = "\x1b[6~"; break;
            case Key.F1: s = "\x1bOP"; break;
            case Key.F2: s = "\x1bOQ"; break;
            case Key.F3: s = "\x1bOR"; break;
            case Key.F4: s = "\x1bOS"; break;
            case Key.F5: s = "\x1b[15~"; break;
            case Key.F6: s = "\x1b[17~"; break;
            case Key.F7: s = "\x1b[18~"; break;
            case Key.F8: s = "\x1b[19~"; break;
            case Key.F9: s = "\x1b[20~"; break;
            case Key.F10: s = "\x1b[21~"; break;
            case Key.F11: s = "\x1b[23~"; break;
            case Key.F12: s = "\x1b[24~"; break;
        }

        if (s == null)
        {
            // Ctrl+字母 → 控制字符
            if (ctrl && key >= Key.A && key <= Key.Z)
            {
                s = ((char)(key - Key.A + 1)).ToString();
            }
            else if (ctrl && key == Key.Space) { s = "\0"; }
            else if (ctrl && key == Key.Oem2) { s = "\x1f"; } // Ctrl+/
            else if (ctrl && key == Key.OemOpenBrackets) { s = "\x1b"; } // Ctrl+[
            else if (ctrl && key == Key.Oem5) { s = "\x1c"; } // Ctrl+\
            else if (ctrl && key == Key.OemCloseBrackets) { s = "\x1d"; } // Ctrl+]
            else if (ctrl && key == Key.Oem6) { s = "\x1e"; } // Ctrl+^
        }

        if (s != null && alt && s.Length > 0 && s[0] != '\x1b')
        {
            s = "\x1b" + s;
        }
        return s;
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (_emulator == null) return;
        if (string.IsNullOrEmpty(e.Text)) return;
        // 可打印字符 / IME 输入
        var text = e.Text;
        // 换行/回车特殊处理
        text = text.Replace("\r\n", "\r").Replace("\n", "\r");
        SendBytes(text);
        e.Handled = true;
    }
}
