using System.Runtime.InteropServices;

namespace FlowWord.Core;

// HostWindow 是不可见的系统消息窗口：接收全局快捷键与托盘图标消息，也作为后台学习引擎的宿主窗口
internal sealed class HostWindow
{
    private const int TrayMessage = Win32.WM_USER + 1;
    private static Win32.WndProc? procedure;   // 必须常驻引用，防止回调被回收
    private readonly Dictionary<int, Action> hotkeys = new();
    private int nextHotkey = 1;
    // 独立测试用例不得占用用户常用键，也不能意外操作播放器或剪贴板。
    private readonly bool simulateKeys = TestHooks.Enabled && Environment.GetEnvironmentVariable("FLOWWORD_NATIVE_TEST_HOTKEYS") == "isolated";
    private bool trayAdded;
    private IntPtr trayIcon;
    public IntPtr Handle { get; }
    public event Action? TrayClick;
    public event Action<int>? TrayMenu;
    public event Action? ClipboardChanged;
    private const uint ClipboardUpdate = 0x031D;
    [DllImport("user32.dll")] private static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    public void WatchClipboard(bool enabled)
    {
        if (enabled) AddClipboardFormatListener(Handle);
        else RemoveClipboardFormatListener(Handle);
    }

    public HostWindow()
    {
        procedure = Procedure;
        var instance = Win32.GetModuleHandle(null);
        var cls = new Win32.WNDCLASSEX { cbSize = Marshal.SizeOf<Win32.WNDCLASSEX>(), lpfnWndProc = procedure, hInstance = instance, lpszClassName = "FlowWordHostWindow" };
        Win32.RegisterClassEx(ref cls);
        // 普通弹出窗口但从不显示，也不进任务栏；WebView2 引擎需要一个真实窗口作为宿主
        Handle = Win32.CreateWindowEx(Win32.WS_EX_TOOLWINDOW, "FlowWordHostWindow", "FlowWord Host", unchecked((int)0x80000000), 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
        // 让托盘和悬浮球的系统菜单跟随当前主题
        RefreshMenuTheme();
    }

    public void RefreshMenuTheme()
    {
        try
        {
            var mode = Theme.Requested switch { Microsoft.UI.Xaml.ElementTheme.Dark => 2, Microsoft.UI.Xaml.ElementTheme.Light => 3, _ => 1 };
            SetPreferredAppMode(mode);
            AllowDarkModeForWindow(Handle, Theme.EffectiveDark);
            FlushMenuThemes();
        }
        catch { }
    }

    [DllImport("uxtheme.dll", EntryPoint = "#135")] private static extern int SetPreferredAppMode(int mode);
    [DllImport("uxtheme.dll", EntryPoint = "#133")] private static extern bool AllowDarkModeForWindow(IntPtr hwnd, bool allow);
    [DllImport("uxtheme.dll", EntryPoint = "#136")] private static extern void FlushMenuThemes();

    // RegisterHotkey 注册系统级快捷键 accelerator（如 Control+Alt+F9），成功返回编号，被占用返回 0
    public int RegisterHotkey(string accelerator, Action action)
    {
        if (!Hotkeys.TryParse(accelerator, out var modifiers, out var key)) return 0;
        var id = nextHotkey++;
        if (simulateKeys && accelerator == Environment.GetEnvironmentVariable("FLOWWORD_NATIVE_TEST_BUSY_KEY")) return 0;
        if (!simulateKeys && !Win32.RegisterHotKey(Handle, id, modifiers | Win32.MOD_NOREPEAT, key)) return 0;
        hotkeys[id] = action; return id;
    }

    // UnregisterHotkey 取消编号为 id 的快捷键
    public void UnregisterHotkey(int id) { if (id == 0) return; if (!simulateKeys) Win32.UnregisterHotKey(Handle, id); hotkeys.Remove(id); }

    // ShowTray 显示托盘图标，tip 为悬停提示
    public void ShowTray(string tip)
    {
        var data = TrayData(tip);
        data.uFlags = 0x1 | 0x2 | 0x4;   // NIF_MESSAGE | NIF_ICON | NIF_TIP
        trayAdded = Win32.Shell_NotifyIcon(trayAdded ? 1 : 0, ref data) || trayAdded;
    }

    // Balloon 用托盘气泡提示 title 与 text，例如关闭主窗口后提醒仍在后台运行
    public void Balloon(string title, string text)
    {
        var data = TrayData("FloWord");
        data.uFlags = 0x10; data.szInfoTitle = title; data.szInfo = text; data.dwInfoFlags = 0x1;
        Win32.Shell_NotifyIcon(1, ref data);
    }

    public void RemoveTray()
    {
        if (!trayAdded) return;
        var data = TrayData("");
        Win32.Shell_NotifyIcon(2, ref data);
        trayAdded = false;
        if (trayIcon != IntPtr.Zero) { Win32.DestroyIcon(trayIcon); trayIcon = IntPtr.Zero; }
    }

    private Win32.NOTIFYICONDATA TrayData(string tip)
    {
        if (trayIcon == IntPtr.Zero)
        {
            // 按系统当前 DPI 托盘图标物理像素尺寸（如 16/20/24/32px）点对点加载，避免 16px 被拉糊
            var cx = Math.Max(16, Win32.GetSystemMetrics(Win32.SM_CXSMICON));
            var cy = Math.Max(16, Win32.GetSystemMetrics(Win32.SM_CYSMICON));
            trayIcon = Win32.LoadImage(IntPtr.Zero, Path.Combine(AppPaths.AppDir, "Assets", "FlowWord.ico"), 1, cx, cy, 0x10);
        }
        return new Win32.NOTIFYICONDATA { cbSize = Marshal.SizeOf<Win32.NOTIFYICONDATA>(), hWnd = Handle, uID = 1, uCallbackMessage = TrayMessage, hIcon = trayIcon, szTip = tip, szInfo = "", szInfoTitle = "" };
    }

    // ShowMenu 在光标处弹出托盘菜单，items 为（编号，文字）列表，编号 0 表示分隔线
    public void ShowMenu(IEnumerable<(int Id, string Text)> items)
    {
        var chosen = Popup(items.Select(item => (item.Id, item.Text, false)));
        if (chosen != 0) TrayMenu?.Invoke(chosen);
    }

    // ShowMenu 弹出带勾选状态的菜单，选中后调用 chosen（编号 0 表示取消）；关闭后把焦点还给原来的程序
    public void ShowMenu(IEnumerable<(int Id, string Text, bool Checked)> items, Action<int> chosen,
        IReadOnlyDictionary<int, (int Id, string Text, bool Checked)[]>? sections = null)
    {
        var previous = Win32.GetForegroundWindow();
        if (previous == IntPtr.Zero || previous == Handle) previous = InputWatcher.LastExternal;
        var choice = Popup(items, sections);
        if (previous != IntPtr.Zero && Win32.GetForegroundWindow() == Handle) Win32.SetForegroundWindow(previous);
        chosen(choice);
    }

    [DllImport("user32.dll", EntryPoint = "AppendMenuW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool AddSection(IntPtr menu, uint flags, IntPtr child, string title);

    private int Popup(IEnumerable<(int Id, string Text, bool Checked)> items,
        IReadOnlyDictionary<int, (int Id, string Text, bool Checked)[]>? sections = null)
    {
        var menu = Win32.CreatePopupMenu();
        foreach (var (id, text, check) in items)
        {
            if (sections is not null && sections.TryGetValue(id, out var children))
            {
                var child = Win32.CreatePopupMenu();
                foreach (var (code, label, ticked) in children)
                    Win32.AppendMenu(child, ticked ? 0x8u : 0u, (uint)code, label);
                if (!AddSection(menu, 0x10, child, text)) Win32.DestroyMenu(child);
            }
            else Win32.AppendMenu(menu, id == 0 ? 0x800u : check ? 0x8u : 0u, (uint)id, id == 0 ? null : text);
        }
        Win32.GetCursorPos(out var point);
        Win32.SetForegroundWindow(Handle);
        var chosen = Win32.TrackPopupMenuEx(menu, 0x100 | 0x20, point.X, point.Y, Handle, IntPtr.Zero);   // TPM_RETURNCMD | TPM_RIGHTBUTTON
        Win32.DestroyMenu(menu);
        return (int)chosen;
    }

    private IntPtr Procedure(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == ClipboardUpdate) { ClipboardChanged?.Invoke(); return IntPtr.Zero; }
        if (message == Win32.WM_HOTKEY && hotkeys.TryGetValue(wParam.ToInt32(), out var action)) { action(); return IntPtr.Zero; }
        if (message == TrayMessage)
        {
            var mouse = lParam.ToInt32() & 0xFFFF;
            if (mouse == Win32.WM_LBUTTONUP || mouse == Win32.WM_LBUTTONDBLCLK) TrayClick?.Invoke();
            else if (mouse == Win32.WM_RBUTTONUP) TrayMenu?.Invoke(-1);
            return IntPtr.Zero;
        }
        return Win32.DefWindowProc(hwnd, message, wParam, lParam);
    }
}
