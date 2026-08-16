using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using conhost.ViewModels;

namespace conhost.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _vm;
    private bool _maximized;
    private WindowState _stateBeforeMaximize;

    // resize 状态
    private bool _resizing;
    private Point _resizeStartPoint;
    private Size _resizeStartSize;

    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _vm = DataContext as MainViewModel;
        if (_vm == null) return;

        // 终端 ↔ 外部桥接
        Term.Emulator = _vm.Emulator;
        Term.TermConfig = _vm.Theme;
        Term.ResizeRequested += (cols, rows) => _vm.OnTerminalResize(cols, rows);
        Term.PasteRequested += bytes => _vm.WriteToPty(bytes);
        Term.CopyRequested += text => CopyToClipboard(text);
        Term.ScrollChanged += () => _vm.UpdateScrollInfo();

        // 滚动条双向同步
        Scroll.OffsetChanged += offset =>
        {
            _vm.OnScrollBarChanged(offset);
            Term.InvalidateVisual();
        };

        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.ScrollOffset))
            {
                Scroll.Offset = _vm.ScrollOffset;
            }
            else if (e.PropertyName == nameof(MainViewModel.ScrollTotal))
            {
                Scroll.TotalLines = _vm.ScrollTotal;
            }
            else if (e.PropertyName == nameof(MainViewModel.ScrollView))
            {
                Scroll.ViewLines = _vm.ScrollView;
            }
        };

        // 标题栏拖动
        TitleBar.PointerPressed += OnTitleBarPressed;
        TitleBar.PointerMoved += OnTitleBarMoved;

        // 窗口按钮
        MinButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaxButton.Click += (_, _) => ToggleMaximize();
        CloseButton.Click += (_, _) => Close();
        AttachTitleBarButtonHover(MinButton,   normalBg: "#F3F3F3", hoverBg: "#E5E5E5", pressedBg: "#CDCDCD", hoverFg: "#000000");
        AttachTitleBarButtonHover(MaxButton,   normalBg: "#F3F3F3", hoverBg: "#E5E5E5", pressedBg: "#CDCDCD", hoverFg: "#000000");
        AttachTitleBarButtonHover(CloseButton, normalBg: "#F3F3F3", hoverBg: "#E81123", pressedBg: "#C42B1C", hoverFg: "#FFFFFF");

        // 菜单栏已移除，功能全部进标题栏右键系统菜单

        // shell 退出后自动关闭窗口（延迟一下，让用户看到最后输出）
        _vm.Session.ProcessExited += _ => Dispatcher.UIThread.Post(async () =>
        {
            await System.Threading.Tasks.Task.Delay(500);
            Close();
        });

        // resize 手柄
        ResizeGrip.PointerPressed += OnResizePressed;
        ResizeGrip.PointerMoved += OnResizeMoved;
        ResizeGrip.PointerReleased += OnResizeReleased;
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (_vm == null) return;
        Term.Focus();
        await _vm.StartAsync();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        _vm?.SaveSettings();
        _vm?.Dispose();
    }

    // ---------- 标题栏 ----------

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsRightButtonPressed)
        {
            ShowSystemMenu();
            e.Handled = true;
            return;
        }
        if (!props.IsLeftButtonPressed) return;
        if (e.GetPosition(this).X > Width - 140) return; // 别挡按钮
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        BeginMoveDrag(e);
        e.Handled = true;
    }

    /// <summary>右击标题栏弹出系统菜单（仿 Windows conhost）。</summary>
    private ContextMenu? _systemMenu;

    private void ShowSystemMenu()
    {
        // 关闭旧的，防止多个系统菜单叠加
        _systemMenu?.Close();
        _systemMenu = null;

        var miMin = new MenuItem { Header = "最小化(N)" };
        miMin.Click += (_, _) => WindowState = WindowState.Minimized;
        var miMax = new MenuItem { Header = "最大化(X)" };
        miMax.Click += (_, _) => { WindowState = WindowState.Maximized; _maximized = true; };
        var miNew = new MenuItem { Header = "新建窗口" };
        miNew.Click += (_, _) => SpawnNewWindow();
        var miDef = new MenuItem { Header = "默认值(D)" };
        miDef.Click += (_, _) => OpenSettings(saveAsDefault: true);
        var miProp = new MenuItem { Header = "属性(P)" };
        miProp.Click += (_, _) => OpenSettings(saveAsDefault: false);
        var miAbout = new MenuItem { Header = "关于(A)" };
        miAbout.Click += (_, _) => ShowAbout();
        var miClose = new MenuItem { Header = "关闭(C)" };
        miClose.Click += (_, _) => Close();

        // 编辑子菜单：复制 / 粘贴 / 全选
        var miEdit = new MenuItem { Header = "编辑(E)" };
        var miCopy = new MenuItem { Header = "复制" };
        miCopy.Click += (_, _) => CopySelection();
        var miPaste = new MenuItem { Header = "粘贴" };
        miPaste.Click += (_, _) => Term.PasteAsync();
        var miSelAll = new MenuItem { Header = "全选" };
        miSelAll.Click += (_, _) => Term.SelectAll();
        miEdit.Items.Add(miCopy);
        miEdit.Items.Add(miPaste);
        miEdit.Items.Add(new Separator());
        miEdit.Items.Add(miSelAll);

        var menu = new ContextMenu();
        menu.Items.Add(miMin);
        menu.Items.Add(miMax);
        menu.Items.Add(new Separator());
        menu.Items.Add(miNew);
        menu.Items.Add(miEdit);
        menu.Items.Add(miDef);
        menu.Items.Add(miProp);
        menu.Items.Add(miAbout);
        menu.Items.Add(new Separator());
        menu.Items.Add(miClose);
        _systemMenu = menu;
        menu.Open(TitleBar);
    }

    private void OnTitleBarMoved(object? sender, PointerEventArgs e)
    {
        // 无操作（BeginMoveDrag 已接管）
    }

    private void ToggleMaximize()
    {
        if (_maximized)
        {
            WindowState = _stateBeforeMaximize;
            _maximized = false;
        }
        else
        {
            _stateBeforeMaximize = WindowState;
            WindowState = WindowState.Maximized;
            _maximized = true;
        }
    }

    /// <summary>
    /// 给标题栏按钮手动挂 hover/press 变色（Fluent 模板会吞掉 Style :pointerover 的 Background setter，
    /// 必须直接改 Background/Foreground 才能可靠生效）。
    /// </summary>
    private static void AttachTitleBarButtonHover(Button btn, string normalBg, string hoverBg, string pressedBg, string hoverFg)
    {
        var bgNormal = new SolidColorBrush(Color.Parse(normalBg));
        var fgNormal = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33));
        var bgHover = new SolidColorBrush(Color.Parse(hoverBg));
        var fgHover = new SolidColorBrush(Color.Parse(hoverFg));
        var bgPressed = new SolidColorBrush(Color.Parse(pressedBg));

        void Reset() { btn.Background = bgNormal; btn.Foreground = fgNormal; }
        btn.Background = bgNormal;
        btn.Foreground = fgNormal;
        btn.PointerEntered += (_, _) => { btn.Background = bgHover; btn.Foreground = fgHover; };
        btn.PointerExited  += (_, _) => Reset();
        btn.PointerPressed += (_, _) => { btn.Background = bgPressed; };
        btn.PointerReleased += (_, _) => { btn.Background = bgHover; };
    }

    // ---------- resize 手柄 ----------

    private void OnResizePressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _resizing = true;
        _resizeStartPoint = e.GetPosition(this);
        _resizeStartSize = new Size(Width, Height);
        e.Pointer.Capture(ResizeGrip);
        e.Handled = true;
    }

    private void OnResizeMoved(object? sender, PointerEventArgs e)
    {
        if (!_resizing) return;
        var pos = e.GetPosition(this);
        double dx = pos.X - _resizeStartPoint.X;
        double dy = pos.Y - _resizeStartPoint.Y;
        Width = Math.Max(MinWidth, _resizeStartSize.Width + dx);
        Height = Math.Max(MinHeight, _resizeStartSize.Height + dy);
        e.Handled = true;
    }

    private void OnResizeReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_resizing) return;
        _resizing = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    // ---------- 菜单动作 ----------

    private async void CopyToClipboard(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard != null)
            await clipboard.SetTextAsync(text);
    }

    private void CopySelection()
    {
        CopyToClipboard(Term.GetSelectedText());
    }

    private void SpawnNewWindow()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe == null) return;
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        }
        catch { /* 无法启动新窗口则忽略 */ }
    }

    private async void OpenSettings(bool saveAsDefault)
    {
        if (_vm == null) return;
        var dlg = new SettingsWindow(_vm.Theme);
        var result = await dlg.ShowDialog<bool?>(this);
        if (result == true)
        {
            _vm.SaveSettings();
            Term.TermConfig = _vm.Theme; // 触发重建字体与重绘
            Term.InvalidateVisual();
        }
        // 强制把焦点拉回终端，避免 SettingsWindow 关闭后焦点落在已销毁控件
        // 触发 [Control] PlatformImpl is null 日志
        Term.Focus();
    }

    private void ShowAbout()
    {
        var dlg = new AboutWindow();
        dlg.ShowDialog(this);
    }
}
