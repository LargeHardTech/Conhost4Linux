using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace conhost.Models;

/// <summary>
/// 配置持久化：System.Text.Json source generator 序列化（NativeAOT 兼容）。
/// 配置文件位置：~/.config/conhost-linux/config.json（遵循 XDG 惯例）。
/// </summary>
[JsonSerializable(typeof(TerminalTheme))]
public partial class ConhostJsonContext : JsonSerializerContext;

public static class ConfigStore
{
    private static readonly string ConfigDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".config", "conhost-linux");

    public static string ConfigPath => Path.Combine(ConfigDir, "config.json");

    public static TerminalTheme Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var theme = JsonSerializer.Deserialize(json, ConhostJsonContext.Default.TerminalTheme);
                if (theme != null) return theme;
            }
        }
        catch { /* 配置损坏则用默认 */ }
        return new TerminalTheme();
    }

    public static void Save(TerminalTheme theme)
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            var json = JsonSerializer.Serialize(theme, ConhostJsonContext.Default.TerminalTheme);
            File.WriteAllText(ConfigPath, json);
        }
        catch { /* 保存失败不致命 */ }
    }
}
