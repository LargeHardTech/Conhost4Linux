using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace conhost.Controls;

/// <summary>
/// 经典 Windows 灰色 3D 滚动条（conhost 风格）：
/// 轨道 + 滑块 + 上下箭头按钮，支持点击翻页、拖动滑块、滚轮。
/// </summary>
public sealed class ClassicScrollBar : Control
{
    private const double BarWidth = 17;
    private const double ArrowHeight = 17;
    private const double MinSliderHeight = 22;

    private bool _dragging;
    private double _dragStartY;
    private int _dragStartOffset;

    private int _totalLines = 1;
    private int _viewLines = 1;
    private int _offset;

    public event Action<int>? OffsetChanged;

    public int TotalLines
    {
        get => _totalLines;
        set
        {
            int v = Math.Max(1, value);
            if (_totalLines == v) return;
            _totalLines = v;
            Offset = Math.Clamp(_offset, 0, Math.Max(0, _totalLines - _viewLines));
            InvalidateVisual();
        }
    }

    public int ViewLines
    {
        get => _viewLines;
        set
        {
            int v = Math.Max(1, value);
            if (_viewLines == v) return;
            _viewLines = v;
            Offset = Math.Clamp(_offset, 0, Math.Max(0, _totalLines - _viewLines));
            InvalidateVisual();
        }
    }

    public int Offset
    {
        get => _offset;
        set
        {
            int v = Math.Clamp(value, 0, Math.Max(0, _totalLines - _viewLines));
            if (_offset == v) return;
            _offset = v;
            InvalidateVisual();
            OffsetChanged?.Invoke(v);
        }
    }

    public bool CanScroll => _totalLines > _viewLines;

    public ClassicScrollBar()
    {
        Width = BarWidth;
        ClipToBounds = true;
        Focusable = false;
    }

    protected override Size MeasureOverride(Size availableSize)
        => new(BarWidth, Math.Max(ArrowHeight * 2 + MinSliderHeight, availableSize.Height));

    // ---------- 绘制 ----------

    private static readonly IBrush BtnFace = new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0));
    private static readonly IBrush TrackFace = new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0));
    private static readonly IBrush SliderFace = new SolidColorBrush(Color.FromRgb(0xC0, 0xC0, 0xC0));
    private static readonly IBrush SliderFaceHot = new SolidColorBrush(Color.FromRgb(0xD5, 0xD5, 0xD5));
    private static readonly IBrush LightEdge = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
    private static readonly IBrush DarkEdge = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80));
    private static readonly IBrush BlackEdge = new SolidColorBrush(Color.FromRgb(0x40, 0x40, 0x40));

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;

        // 轨道
        context.FillRectangle(TrackFace, new Rect(0, 0, w, h));
        context.DrawRectangle(new Pen(DarkEdge), new Rect(0, 0, w - 1, h - 1));

        // 上箭头
        DrawButton(context, new Rect(0, 0, w, ArrowHeight), true, _hoverTop);
        // 下箭头
        DrawButton(context, new Rect(0, h - ArrowHeight, w, ArrowHeight), false, _hoverBottom);

        // 滑块
        var slider = GetSliderRect();
        if (slider.Height >= 8)
        {
            context.FillRectangle(_dragging ? SliderFaceHot : SliderFace, slider);
            // 3D 边框
            context.DrawLine(new Pen(LightEdge), new Point(slider.Left, slider.Bottom), new Point(slider.Left, slider.Top));
            context.DrawLine(new Pen(LightEdge), new Point(slider.Left, slider.Top), new Point(slider.Right, slider.Top));
            context.DrawLine(new Pen(DarkEdge), new Point(slider.Right, slider.Top), new Point(slider.Right, slider.Bottom));
            context.DrawLine(new Pen(DarkEdge), new Point(slider.Right, slider.Bottom), new Point(slider.Left, slider.Bottom));
        }
    }

    private bool _hoverTop, _hoverBottom;

    private void DrawButton(DrawingContext context, Rect rect, bool up, bool hover)
    {
        context.FillRectangle(hover ? SliderFaceHot : BtnFace, rect);
        context.DrawRectangle(new Pen(BlackEdge), rect);
        // 三角形
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50)), 1);
        double cx = rect.Center.X;
        double cy = rect.Center.Y;
        if (up)
        {
            var tri = new StreamGeometry();
            using (var g = tri.Open())
            {
                g.BeginFigure(new Point(cx, cy - 3), false);
                g.LineTo(new Point(cx - 4, cy + 2));
                g.LineTo(new Point(cx + 4, cy + 2));
                g.EndFigure(false);
            }
            context.DrawGeometry(null, pen, tri);
        }
        else
        {
            var tri = new StreamGeometry();
            using (var g = tri.Open())
            {
                g.BeginFigure(new Point(cx, cy + 3), false);
                g.LineTo(new Point(cx - 4, cy - 2));
                g.LineTo(new Point(cx + 4, cy - 2));
                g.EndFigure(false);
            }
            context.DrawGeometry(null, pen, tri);
        }
    }

    private Rect GetSliderRect()
    {
        double trackTop = ArrowHeight;
        double trackBottom = Bounds.Height - ArrowHeight;
        double trackHeight = trackBottom - trackTop;
        if (trackHeight < MinSliderHeight) trackHeight = MinSliderHeight;

        double sliderHeight = Math.Max(MinSliderHeight, trackHeight * _viewLines / _totalLines);
        double maxSliderTop = trackHeight - sliderHeight;
        double ratio = _totalLines > _viewLines
            ? (double)_offset / (_totalLines - _viewLines)
            : 0;
        double top = trackTop + Math.Clamp(ratio, 0, 1) * maxSliderTop;
        return new Rect(1, top, Bounds.Width - 2, sliderHeight);
    }

    // ---------- 交互 ----------

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pos = e.GetPosition(this).Y;
        double h = Bounds.Height;

        if (pos < ArrowHeight)
        {
            Offset -= 3;
            e.Handled = true;
            return;
        }
        if (pos > h - ArrowHeight)
        {
            Offset += 3;
            e.Handled = true;
            return;
        }

        var slider = GetSliderRect();
        if (pos >= slider.Top && pos <= slider.Bottom)
        {
            _dragging = true;
            _dragStartY = pos;
            _dragStartOffset = _offset;
            e.Pointer.Capture(this);
            InvalidateVisual();
            e.Handled = true;
        }
        else
        {
            // 翻页
            Offset += pos < slider.Top ? -_viewLines : _viewLines;
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging)
        {
            var pos = e.GetPosition(this).Y;
            double trackTop = ArrowHeight;
            double trackBottom = Bounds.Height - ArrowHeight;
            double trackHeight = trackBottom - trackTop;
            double sliderHeight = Math.Max(MinSliderHeight, trackHeight * _viewLines / _totalLines);
            double maxSliderTop = trackHeight - sliderHeight;
            if (maxSliderTop <= 0) return;

            double delta = pos - _dragStartY;
            int newOffset = _dragStartOffset + (int)Math.Round(delta / maxSliderTop * (_totalLines - _viewLines));
            Offset = newOffset;
            e.Handled = true;
        }
        else
        {
            double pos = e.GetPosition(this).Y;
            bool overTop = pos < ArrowHeight;
            bool overBottom = pos > Bounds.Height - ArrowHeight;
            if (overTop != _hoverTop || overBottom != _hoverBottom)
            {
                _hoverTop = overTop;
                _hoverBottom = overBottom;
                InvalidateVisual();
            }
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging)
        {
            _dragging = false;
            e.Pointer.Capture(null);
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Offset -= (int)Math.Round(e.Delta.Y * 3);
        e.Handled = true;
    }
}
