using System.Text.Json.Nodes;

namespace FlowWord.Core;

// HotkeyManager 管理系统级快捷键，与 Electron 版共用 desktopShortcuts 配置
internal sealed class HotkeyManager
{
    public static readonly (string Action, string Fallback)[] Actions = [("capture", "Control+Q"), ("toggle-playback", "Control+Alt+F8"), ("repeat-sentence", "Control+Alt+F7"), ("translate-clipboard", "Control+Alt+F10"), ("silent-ocr", "Control+Alt+F11"), ("mini-lookup", ""), ("capture-ask", "")];
    private readonly Dictionary<string, int> ids = new();
    private readonly SemaphoreSlim editing = new(1, 1);
    // 录制过程中按到已注册的快捷键，应反馈冲突而不是触发旧动作。
    internal Action<string>? Recorder { get; set; }

    private int Register(string action, string shortcut)
    {
        if (shortcut.Length == 0) return 0;
        return App.Host.RegisterHotkey(shortcut, () =>
        {
            if (Recorder is { } record && Win32.GetForegroundWindow() == App.ShellHandle) { record(shortcut); return; }
            if (Current.GetValueOrDefault(action) == shortcut) Run(action);
        });
    }
    public Dictionary<string, string> Current { get; } = new();
    public string Errors { get; private set; } = "";
    public event Action? Changed;   // 快捷键注册完成或被用户修改后触发，界面上的键帽据此刷新

    public bool IsBound(string action) => ids.GetValueOrDefault(action) != 0;
    public string Shortcut(string action) => Current.TryGetValue(action, out var value) ? value : Actions.First(item => item.Action == action).Fallback;

    // RegisterAll 启动时按保存的组合注册，失败的记在 Errors 里给设置页提示
    public void RegisterAll()
    {
        var saved = App.Settings.Get("desktopShortcuts") as JsonObject;
        var errors = new List<string>();
        var requested = new Dictionary<string, string>();
        var reserved = new HashSet<string>();
        foreach (var (action, fallback) in Actions)
        {
            var value = saved?[action]?.ToString() ?? (action == "capture" ? App.Settings.Text("shortcut") : null) ?? fallback;
            var chosen = value.Length == 0 && saved?[action] is not null ? "" :
                Hotkeys.TryParse(value, out var mods, out var key) ? Hotkeys.Format(mods, key) : fallback;
            requested[action] = chosen;
            reserved.Add(chosen);
        }
        // 先尝试所有用户指定的按键，任何临时回退都不能抢走另一个动作指定的键。
        var claimed = new HashSet<string>();
        foreach (var (action, shortcut) in requested)
        {
            var id = shortcut.Length == 0 || !claimed.Add(shortcut) ? 0 : Register(action, shortcut);
            ids[action] = id;
            Current[action] = id == 0 ? "" : shortcut;
        }
        foreach (var (action, fallback) in Actions)
        {
            var chosen = requested[action];
            if (ids[action] != 0 || chosen.Length == 0) continue;
            if (!reserved.Contains(fallback) && claimed.Add(fallback)) ids[action] = Register(action, fallback);
            if (ids[action] != 0) Current[action] = fallback;
            var state = ids[action] == 0 ? "暂未启用" : "临时使用 " + Hotkeys.Label(fallback);
            errors.Add($"{Name(action)} 的 {Hotkeys.Label(chosen)} 不可用，{state}");
        }
        Errors = string.Join("。", errors);
        Changed?.Invoke();
    }

    public static string Name(string action) => action switch
    {
        "capture" => "框选屏幕翻译", "toggle-playback" => "暂停 / 继续视频", "repeat-sentence" => "重听这一句",
        "translate-clipboard" => "翻译剪贴板", "silent-ocr" => "静默识别", "mini-lookup" => "迷你查词", "capture-ask" => "框选提问", _ => action,
    };

    public Task<string> Change(string action, string shortcut, bool confirmed = false)
    {
        if (shortcut.Length > 100) throw new InvalidOperationException("请检查快捷键。");
        var normalized = Hotkeys.Normalize(shortcut);
        if (!confirmed && Hotkeys.NeedsConsent(normalized))
            throw new InvalidOperationException("请在“设置 → 快捷键”确认使用这个输入键。");
        return Apply(action, normalized);
    }

    public Task<string> Disable(string action) => Apply(action, "");

    // 先尝试注册并保存新键，冲突或写盘失败时仍保留原绑定。
    private async Task<string> Apply(string action, string shortcut)
    {
        if (!Actions.Any(item => item.Action == action)) throw new InvalidOperationException("没有找到这个快捷动作。");
        await editing.WaitAsync();
        try
        {
            var previous = ids.GetValueOrDefault(action);
            var same = Current.GetValueOrDefault(action) == shortcut && (previous != 0 || shortcut.Length == 0);
            var all = App.Settings.Get("desktopShortcuts") as JsonObject ?? new JsonObject();
            if (same && all[action]?.ToString() == shortcut) return shortcut;
            if (shortcut.Length != 0)
            {
                foreach (var (other, value) in Current)
                    if (other != action && value == shortcut && ids.GetValueOrDefault(other) != 0)
                        throw new InvalidOperationException($"{Hotkeys.Label(shortcut)} 已用于“{Name(other)}”。请先更换或停用那一项。");
            }
            var id = same ? previous : Register(action, shortcut);
            if (id == 0 && shortcut.Length != 0)
                throw new InvalidOperationException($"{Hotkeys.Label(shortcut)} 被系统保留或已由其他程序占用。原设置未改动。");
            try
            {
                all[action] = shortcut;
                var patch = new JsonObject { ["desktopShortcuts"] = all };
                if (action == "capture") patch["shortcut"] = shortcut;
                await App.Settings.Merge(patch);
            }
            catch { if (!same) App.Host.UnregisterHotkey(id); throw; }
            if (!same) App.Host.UnregisterHotkey(previous);
            ids[action] = id; Current[action] = shortcut;
            Changed?.Invoke();
            return shortcut;
        }
        finally { editing.Release(); }
    }

    // Run 执行快捷键：框选翻译；暂停 / 重听在学习浏览器处于前台时交给它，否则控制系统里正在播放的视频（任何播放器、网页）
    private static void Run(string action)
    {
        if (action == "capture-ask") { _ = App.Capture.Start(ask: true); return; }
        if (action == "mini-lookup") { UI.MiniLookup.Toggle(); return; }
        if (action == "capture") { _ = App.Capture.Start(); return; }
        if (action == "translate-clipboard") { _ = UI.ClipboardTools.Translate(); return; }
        if (action == "silent-ocr") { _ = UI.ClipboardTools.Recognize(); return; }
        if (App.Shell?.BrowserFocused == true) { App.Shell.SendToBrowser(new JsonObject { ["type"] = "FLOWWORD_COMMAND", ["command"] = action }); return; }
        if (action == "toggle-playback") _ = App.Subtitles.TogglePlayback(); else _ = App.Subtitles.RepeatSentence();
    }

    public void UnregisterAll() { foreach (var id in ids.Values) App.Host.UnregisterHotkey(id); ids.Clear(); }
}
