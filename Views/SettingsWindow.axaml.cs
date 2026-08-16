using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using conhost.Models;

namespace conhost.Views;

/// <summary>
/// conhost 属性对话框：字体、字号、配色、shell。确定后应用并保存。
/// 编辑的是副本，取消不会影响现有配置。
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly TerminalTheme _source;
    private readonly TerminalTheme _edit;

    /// <summary>conhost 经典 16 色（暗色 8 + 亮色 8）。</summary>
    private static readonly uint[] Palette =
    {
        0xFF000000, 0xFF800000, 0xFF008000, 0xFF808000,
        0xFF000080, 0xFF800080, 0xFF008080, 0xFFC0C0C0,
        0xFF808080, 0xFFFF0000, 0xFF00FF00, 0xFFFFFF00,
        0xFF0000FF, 0xFFFF00FF, 0xFF00FFFF, 0xFFFFFFFF,
    };

    public SettingsWindow() : this(new TerminalTheme())
    {
    }
    public SettingsWindow(TerminalTheme theme)
    {
        InitializeComponent();
        _source = theme;
        _edit = new TerminalTheme
        {
            FontFamily = theme.FontFamily,
            FontSize = theme.FontSize,
            DefaultFgArgb = theme.DefaultFgArgb,
            DefaultBgArgb = theme.DefaultBgArgb,
            Shell = theme.Shell,
            Cwd = theme.Cwd,
            Cols = theme.Cols,
            Rows = theme.Rows,
        };

        // 字体：扫描系统安装的等宽字体
        BuildFontList(_edit.FontFamily);

        // 字号
        FontSizeSlider.Value = _edit.FontSize;
        FontSizeLabel.Text = ((int)_edit.FontSize).ToString();
        FontSizeSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty)
            {
                _edit.FontSize = Math.Round(FontSizeSlider.Value);
                FontSizeLabel.Text = ((int)_edit.FontSize).ToString();
                UpdatePreview();
            }
        };

        // 色板
        BuildSwatches(FgPanel, _edit.DefaultFgArgb, true);
        BuildSwatches(BgPanel, _edit.DefaultBgArgb, false);

        ShellBox.Text = _edit.Shell;

        OkButton.Click += OnOk;
        CancelButton.Click += (_, _) => Close();

        UpdatePreview();
    }

    /// <summary>扫描系统字体，过滤出等宽字体填入下拉框，选中当前字体。</summary>
    private void BuildFontList(string currentFont)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var family in FontManager.Current.SystemFonts)
            {
                string name = family.Name;
                if (string.IsNullOrEmpty(name) || !seen.Add(name)) continue;

                var tf = new Typeface(family, FontStyle.Normal, FontWeight.Normal);
                if (IsMonospace(tf)) names.Add(name);
            }
        }
        catch { /* 字体枚举失败则不填充，保持默认 */ }

        names.Sort(StringComparer.OrdinalIgnoreCase);

        // 当前字体不在等宽列表里（用户之前选的非等宽/不存在），也加进去避免下拉框空白
        if (!string.IsNullOrEmpty(currentFont) && !names.Any(n => string.Equals(n, currentFont, StringComparison.OrdinalIgnoreCase)))
        {
            names.Insert(0, currentFont);
        }

        FontCombo.Items.Clear();
        int selected = -1;
        for (int i = 0; i < names.Count; i++)
        {
            FontCombo.Items.Add(new ComboBoxItem { Content = names[i] });
            if (string.Equals(names[i], currentFont, StringComparison.OrdinalIgnoreCase)) selected = i;
        }
        FontCombo.SelectedIndex = selected >= 0 ? selected : (FontCombo.Items.Count > 0 ? 0 : -1);
    }

    private static bool IsMonospace(Typeface tf)
    {
        double wM = Measure(tf, 'M');
        double wi = Measure(tf, 'i');
        double wW = Measure(tf, 'W');
        return Math.Abs(wM - wi) < 0.5 && Math.Abs(wM - wW) < 0.5;
    }

    private static double Measure(Typeface tf, char c)
    {
        var ft = new FormattedText(c.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            tf, 16, Brushes.White);
        return ft.Width;
    }

    private void BuildSwatches(Panel panel, uint current, bool isFg)
    {
        for (int i = 0; i < Palette.Length; i++)
        {
            uint argb = Palette[i];
            var btn = new Button
            {
                Width = 24,
                Height = 22,
                Margin = new Thickness(1.5),
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(2),
                BorderThickness = new Thickness(argb == current ? 2 : 1),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x66, 0x66, 0x66)),
                Background = new SolidColorBrush(Color.FromUInt32(argb)),
                Tag = argb,
            };
            btn.Click += (s, _) =>
            {
                // 用 Click 而非 PointerPressed：Button 内部可能吞掉 PointerPressed
                if (s is not Button b || b.Tag is not uint v) return;
                if (isFg) _edit.DefaultFgArgb = v;
                else _edit.DefaultBgArgb = v;
                HighlightSelection(panel, v);
                UpdatePreview();
            };
            panel.Children.Add(btn);
        }
    }

    private void HighlightSelection(Panel panel, uint selected)
    {
        foreach (var child in panel.Children)
        {
            if (child is Button btn)
            {
                uint v = (uint)btn.Tag!;
                btn.BorderThickness = new Thickness(v == selected ? 2 : 1);
            }
        }
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        _edit.FontFamily = (FontCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? _edit.FontFamily;
        _edit.Shell = string.IsNullOrWhiteSpace(ShellBox.Text) ? _edit.Shell : ShellBox.Text.Trim();
        _edit.FontSize = Math.Round(FontSizeSlider.Value);

        _source.FontFamily = _edit.FontFamily;
        _source.FontSize = _edit.FontSize;
        _source.DefaultFgArgb = _edit.DefaultFgArgb;
        _source.DefaultBgArgb = _edit.DefaultBgArgb;
        _source.Shell = _edit.Shell;

        Close(true);
    }

    private void UpdatePreview()
    {
        if (PreviewBox == null || PreviewText == null) return;
        PreviewBox.Background = new SolidColorBrush(Color.FromUInt32(_edit.DefaultBgArgb));
        PreviewText.Foreground = new SolidColorBrush(Color.FromUInt32(_edit.DefaultFgArgb));
        PreviewText.FontFamily = new FontFamily(_edit.FontFamily);
        PreviewText.FontSize = Math.Clamp(_edit.FontSize, 10, 28);
    }
}
