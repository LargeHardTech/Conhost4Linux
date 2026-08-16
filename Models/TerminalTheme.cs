using System;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Avalonia.Media;

namespace conhost.Models;

/// <summary>
/// 终端主题配置：字体、字号、默认配色、shell、工作目录。
/// 可序列化到 JSON（NativeAOT 下用 source generator）。
/// </summary>
public sealed class TerminalTheme
{
    public string FontFamily { get; set; } = DefaultFont();

    public double FontSize { get; set; } = 16;

    /// <summary>默认前景色 ARGB。</summary>
    public uint DefaultFgArgb { get; set; } = 0xFFCCCCCC;

    /// <summary>默认背景色 ARGB。</summary>
    public uint DefaultBgArgb { get; set; } = 0xFF0C0C0C;

    /// <summary>启动的 shell 路径。</summary>
    public string Shell { get; set; } = "/bin/bash";

    /// <summary>工作目录（空 = 当前目录）。</summary>
    public string Cwd { get; set; } = "";

    /// <summary>窗口启动尺寸（字符列数 x 行数）。</summary>
    public int Cols { get; set; } = 100;

    public int Rows { get; set; } = 30;

    [JsonIgnore]
    public IBrush DefaultFgColor => MakeBrush(DefaultFgArgb);

    [JsonIgnore]
    public IBrush DefaultBgColor => MakeBrush(DefaultBgArgb);

    private static IBrush MakeBrush(uint argb)
    {
        var color = Color.FromUInt32(argb);
        return new SolidColorBrush(color);
    }

    private static string DefaultFont()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return "Consolas";   // Windows 自带，确定存在且严格等宽（Cascadia Mono 需装 Windows Terminal）
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return "Menlo";
        return "DejaVu Sans Mono";
    }
}
