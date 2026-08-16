using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Porta.Pty;

namespace conhost.Terminals;

/// <summary>
/// PTY 会话：启动 shell 进程，把输出字节流喂给终端模拟器，把用户输入写回 PTY。
/// Windows 上用 ConPTY（cmd.exe），Linux/macOS 上用 forkpty（/bin/bash）。
/// </summary>
public sealed class PtySession : IDisposable
{
    private readonly TerminalEmulator _emulator;
    private IPtyConnection? _conn;
    private CancellationTokenSource? _cts;
    private readonly object _writeLock = new();
    private Task? _readLoop;
    private volatile bool _running;

    // ConPTY 就绪保护：刚 Spawn 后立刻 Resize 会抛 InvalidOperationException，
    // 所以启动初期把 resize 请求排队，等 ConPTY 就绪后一次性应用。
    private volatile bool _resizeAllowed;
    private (int Cols, int Rows)? _pendingSize;

    public TerminalEmulator Emulator => _emulator;
    public int? Pid => _conn?.Pid;

    public event Action<int>? ProcessExited;

    public PtySession(TerminalEmulator emulator)
    {
        _emulator = emulator;
    }

    public static string DefaultShell => RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
        ? Path.Combine(Environment.SystemDirectory, "cmd.exe")
        : "/bin/bash";

    public async Task StartAsync(string? shell = null, string? cwd = null)
    {
        shell ??= DefaultShell;
        cwd ??= Environment.CurrentDirectory;

        var options = new PtyOptions
        {
            Name = "conhost-linux",
            Cols = _emulator.Cols,
            Rows = _emulator.Rows,
            Cwd = cwd,
            App = shell,
            Environment = new System.Collections.Generic.Dictionary<string, string>
            {
                ["TERM"] = "xterm-256color",
                ["COLORTERM"] = "truecolor",
            },
        };

        _cts = new CancellationTokenSource();
        _conn = await PtyProvider.SpawnAsync(options, _cts.Token);
        _running = true;

        // 模拟器应答（DSR/DA 等）写回 PTY
        _emulator.AnswerData += Write;

        _readLoop = Task.Run(ReadLoopAsync);
        _conn.ProcessExited += (_, e) =>
        {
            _running = false;
            ProcessExited?.Invoke(e.ExitCode);
        };

        // 等 ConPTY 就绪后再放行 resize（避免启动期的 InvalidOperationException 噪音）
        _ = Task.Run(async () =>
        {
            await Task.Delay(500);
            _resizeAllowed = true;
            if (_pendingSize is { } p && _conn != null)
            {
                try { _conn.Resize(p.Cols, p.Rows); } catch { }
                _pendingSize = null;
            }
        });
    }

    private async Task ReadLoopAsync()
    {
        var buffer = new byte[8192];
        try
        {
            while (_running && _conn is { } c)
            {
                int n = await c.ReaderStream.ReadAsync(buffer, 0, buffer.Length, _cts!.Token);
                if (n <= 0) break;
                _emulator.Process(buffer, 0, n);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* 进程结束导致的读异常，忽略 */ }
        finally
        {
            _running = false;
        }
    }

    /// <summary>把用户输入（文本或按键字节）写入 PTY。</summary>
    public void Write(string text)
    {
        if (string.IsNullOrEmpty(text) || _conn is not { } c) return;
        WriteBytes(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>把原始字节写入 PTY。</summary>
    public void WriteBytes(byte[] bytes)
    {
        if (bytes is not { Length: > 0 } || _conn is not { } c) return;
        lock (_writeLock)
        {
            try
            {
                c.WriterStream.Write(bytes, 0, bytes.Length);
                c.WriterStream.Flush();
            }
            catch { /* 进程已退出 */ }
        }
    }

    public void Resize(int cols, int rows)
    {
        if (_conn == null) return;
        if (!_resizeAllowed)
        {
            // 启动保护期：只记录最新尺寸，就绪后统一应用
            _pendingSize = (cols, rows);
            return;
        }
        try
        {
            _conn.Resize(cols, rows);
        }
        catch { /* 进程可能已退出 */ }
    }

    public void Dispose()
    {
        _running = false;
        _cts?.Cancel();
        _emulator.AnswerData -= Write;
        try { _conn?.Kill(); } catch { }
        try { _conn?.Dispose(); } catch { }
        _cts?.Dispose();
    }
}
