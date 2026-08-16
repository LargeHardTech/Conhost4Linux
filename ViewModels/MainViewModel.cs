using System;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using conhost.Models;
using conhost.Terminals;

namespace conhost.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public TerminalTheme Theme { get; }
    public TerminalEmulator Emulator { get; }
    public PtySession Session { get; }

    [ObservableProperty]
    public partial string WindowTitle { get; set; } = "conhost";

    // 滚动条状态
    [ObservableProperty]
    public partial int ScrollTotal { get; set; } = 1;

    [ObservableProperty]
    public partial int ScrollView { get; set; } = 1;

    [ObservableProperty]
    public partial int ScrollOffset { get; set; } = 0;

    /// <summary>进程退出提示。</summary>
    [ObservableProperty]
    public partial string? ExitMessage { get; set; }

    public MainViewModel()
    {
        Theme = ConfigStore.Load();
        Emulator = new TerminalEmulator(Theme.Cols, Theme.Rows);
        Session = new PtySession(Emulator);

        WindowTitle = "conhost — Linux 控制台窗口主机";

        Emulator.TitleChanged += s =>
            Dispatcher.UIThread.Post(() => WindowTitle = string.IsNullOrEmpty(s) ? "conhost" : s);
        Emulator.ContentsChanged += () =>
            Dispatcher.UIThread.Post(UpdateScrollInfo);
        Session.ProcessExited += code =>
            Dispatcher.UIThread.Post(() => ExitMessage = $"进程已退出，退出码 {code}。按任意键关闭窗口。");
    }

    public async Task StartAsync()
    {
        try
        {
            await Session.StartAsync(Theme.Shell, string.IsNullOrEmpty(Theme.Cwd) ? Environment.CurrentDirectory : Theme.Cwd);
        }
        catch (Exception ex)
        {
            ExitMessage = $"启动 shell 失败：{ex.Message}";
        }
    }

    /// <summary>终端尺寸变化 → PTY resize（由 TerminalControl 触发）。</summary>
    public void OnTerminalResize(int cols, int rows)
    {
        Session.Resize(cols, rows);
    }

    /// <summary>更新滚动条信息。</summary>
    public void UpdateScrollInfo()
    {
        var buffer = Emulator.Active;
        ScrollTotal = buffer.ViewTotalLines;
        ScrollView = Emulator.Rows;
        // 滚动条 offset：0=顶部(最早)  →  ViewOffset：0=底部(最新)
        int maxOffset = Math.Max(0, buffer.Scrollback.Count);
        ScrollOffset = maxOffset - buffer.ViewOffset;
    }

    /// <summary>滚动条被用户操作 → 设置终端视图。</summary>
    public void OnScrollBarChanged(int barOffset)
    {
        var buffer = Emulator.Active;
        int maxOffset = buffer.Scrollback.Count;
        buffer.ViewOffset = Math.Clamp(maxOffset - barOffset, 0, maxOffset);
    }

    /// <summary>把文本写入 PTY（复制/粘贴走这里）。</summary>
    public void WriteToPty(byte[] bytes)
    {
        Session.WriteBytes(bytes);
    }

    public void SaveSettings() => ConfigStore.Save(Theme);

    public void Dispose() => Session.Dispose();
}
