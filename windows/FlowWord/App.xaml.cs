using System.Text.Json.Nodes;
using FlowWord.Core;
using FlowWord.UI;
using FlowWord.UI.Pages;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord;

// App 是原生版入口：单实例运行，启动学习引擎、托盘、全局快捷键、悬浮球与主窗口
public partial class App : Application
{
    internal static SettingsStore Settings { get; } = new();
    internal static DictionaryService Dictionary { get; } = new();
    internal static NetworkProxy Network { get; } = new();
    internal static HotkeyManager Hotkeys { get; } = new();
    internal static CaptureController Capture { get; } = new();
    internal static SubtitleController Subtitles { get; } = new();
    internal static Engine Engine { get; private set; } = null!;
    internal static HostWindow Host { get; private set; } = null!;
    internal static MainWindow? Shell { get; private set; }
    internal static BallWindow? Ball { get; private set; }
    internal static IntPtr ShellHandle => Shell is null ? IntPtr.Zero : WinRT.Interop.WindowNative.GetWindowHandle(Shell);
    private static Mutex? single;
    private static EventWaitHandle? wake;

    public App()
    {
        InitializeComponent();
        // 用户选了深色或浅色时，应用主题在创建窗口前就定下，代码里取的系统颜色才和界面一致
        if (Theme.Saved() is { } saved) RequestedTheme = saved;
        UnhandledException += (_, args) => { args.Handled = true; Shell?.Notice("出现了一个错误：" + args.Message, true); Log(args.Exception); };
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        try { await Launch(); } catch (Exception error) { Log(error); Trace("launch failed: " + error.Message); }
    }

    private async Task Launch()
    {
        // 单实例：再次启动时唤醒已运行的实例并退出
        // 指定了独立数据目录（开发、自动化测试）时按目录区分实例，可与正在使用的正式版同时运行
        var scope = AppPaths.InstanceScope;
        // 更新重启时旧的命名对象可能还在。以实际取得互斥锁为准，不能只看对象是不是新建。
        single = new Mutex(false, "FloWord.Native.Single" + scope);
        bool first;
        try { first = single.WaitOne(0); }
        catch (AbandonedMutexException) { first = true; }
        wake = new EventWaitHandle(false, EventResetMode.AutoReset, "FloWord.Native.Wake" + scope);
        if (!first) { if (TestHooks.Enabled) Trace("another instance owns the mutex"); wake.Set(); Exit(); return; }
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        new Thread(() => { while (wake.WaitOne()) dispatcher.TryEnqueue(() => Shell?.ShowWindow()); }) { IsBackground = true }.Start();

        AppPaths.Ensure();
        try { File.Delete(Path.Combine(AppPaths.DataDir, "startup.log")); } catch { }
        Settings.Load(); Trace("settings loaded");
        // 已下载好的新版本在显示界面前安装：交给新版本的安装步骤，本进程退出，装好后按同样参数重新打开
        if (UpdateService.ApplyAtStartup(Environment.GetCommandLineArgs().Skip(1).ToArray())) { Trace("applying update"); ReleaseInstance(); Environment.Exit(0); return; }
        Engine = new Engine(dispatcher);
        Host = new HostWindow();
        var engineStart = Engine.Start(Host.Handle);
        Hotkeys.RegisterAll(); Trace("hotkeys registered");   // 先注册快捷键，首页键帽显示的就是实际生效的组合
        Shell = new MainWindow(); Trace("main window created");
        var background = Environment.GetCommandLineArgs().Contains("--background");
        if (background) Shell.AppWindow.Hide();
        else if (MainWindow.NoActivateTest) { Shell.AppWindow.Show(false); }
        else Shell.Activate();
        Host.ShowTray("FloWord · 左键打开，右键菜单");
        Host.TrayClick += () => Shell?.ShowWindow();
        Host.TrayMenu += OnTrayMenu;
        if (Hotkeys.Errors.Length > 0) Shell.Notice(Hotkeys.Errors + "，可在设置里换一个", true);
        try { await engineStart; Trace("engine ready"); } catch (Exception error) { Shell.Notice("学习引擎启动失败：" + error.Message, true); Log(error); Trace("engine failed " + error.Message); }
        await Migration.RunPending();
        BookBackup.Start();
        InputWatcher.Start(dispatcher); GlobalText.Start(); ClipboardTools.Start(); BrowserBridge.Start(dispatcher); LiveCaptionMode.SyncAutoBackground(); Trace("global text ready");
        Ball = new BallWindow(); Ball.Place(); Trace("ball placed");
        Capture.Prewarm(); Trace("capture prewarmed");
        TestHooks.Start(dispatcher);
        UpdateService.Start(dispatcher);
        if (!Settings.Flag("native.onboarded") && Shell.Content?.XamlRoot is { } root) await Onboarding.Show(root);
    }

    private void OnTrayMenu(int id)
    {
        if (id == -1)
        {
            var ballVisible = (Settings.Get("desktopBall") as JsonObject)?["visible"]?.GetValue<bool>() != false;
            var items = new List<(int, string)> { (1, "打开 FloWord"), (2, "框选翻译\t" + string.Join("+", Core.Hotkeys.Display(Hotkeys.Shortcut("capture")))), (3, "查词与翻译"), (4, "单词本"), (7, "视频字幕"), (8, "屏幕取词"), (0, ""), (5, ballVisible ? "隐藏悬浮球" : "显示悬浮球"), (6, "设置"), (0, "") };
            if (UpdateService.State == UpdateService.Phase.Ready && UpdateService.Latest is { } ready) items.Add((10, $"重启并更新到 {ready.Version}"));
            var pending = PendingItems;
            items.Add((9, pending.NeedsConfirmation ? $"退出 FloWord（有{pending.Summary}）" : "退出 FloWord"));
            Host.ShowMenu(items);
            return;
        }
        switch (id)
        {
            case 1: Shell?.ShowWindow(); break;
            case 2: _ = Capture.Start(); break;
            case 3: Shell?.Open("lookup"); break;
            case 4: Shell?.Open("wordbook"); break;
            case 5: { var value = Settings.Get("desktopBall") as JsonObject ?? new JsonObject(); value["visible"] = value["visible"]?.GetValue<bool>() == false; _ = Settings.Set("desktopBall", value).ContinueWith(_ => Shell?.DispatcherQueue.TryEnqueue(() => Ball?.ApplySettings())); break; }
            case 6: Shell?.Open("settings"); break;
            case 7: Shell?.Open("video"); break;
            case 8: Shell?.Open("screen"); break;
            case 9:
            case 10:
                _ = RequestExit(id == 10);
                break;
        }
    }

    private static ExitState PendingItems => new(LiveTranslation.HasPendingExport, Shell?.HasBookDrafts == true, LiveTranslation.Exporting);

    private static bool prompting;
    internal static async Task RequestExit(bool update, XamlRoot? owner = null)
    {
        if (prompting) return;
        void Finish() { if (update) UpdateService.InstallNow(); else Quit(); }
        var pending = PendingItems;
        if (!pending.NeedsConfirmation) { Finish(); return; }
        if (owner is not null)
        {
            var writing = pending.Exporting;
            var body = Ui.Stack(10, Ui.Body2(writing
                ? "字幕仍在写入文件。请等导出完成后再重启。"
                : $"你有{pending.Summary}，重启后这些内容会丢失。建议先保存。"));
            var prompt = new ContentDialog
            {
                XamlRoot = owner, Title = writing ? "正在导出字幕" : "重启前先保存？",
                Content = body, DefaultButton = ContentDialogButton.Close,
                CloseButtonText = writing ? "知道了" : "取消",
                PrimaryButtonText = writing ? "" : "放弃并重启更新"
            };
            string? goTo = null;
            if (!writing && pending.Captions)
                body.Children.Add(Ui.Link("去视频字幕页导出", () => { goTo = "video"; prompt.Hide(); }));
            if (!writing && pending.Drafts)
                body.Children.Add(Ui.Link("去单词本保存草稿", () => { goTo = "wordbook"; prompt.Hide(); }));
            prompting = true;
            ContentDialogResult choice;
            try { choice = await prompt.ShowAsync(); }
            catch (Exception error) { Log(error); Shell?.Notice("请先关闭其他对话框，再重试更新。", true); return; }
            finally { prompting = false; }
            if (goTo is not null) Shell?.Open(goTo);
            else if (choice == ContentDialogResult.Primary && !writing)
            {
                if (!pending.CanDiscard(PendingItems))
                    Shell?.Notice("待保存的内容已变化，请核对后再更新。", false);
                else Finish();
            }
            return;
        }
        var options = new List<(int, string, bool)>();
        if (pending.Captions) options.Add((7, pending.Exporting ? "字幕导出中，请稍候" : "返回视频字幕页导出", false));
        if (pending.Drafts) options.Add((4, "返回单词本保存草稿", false));
        if (!pending.Exporting)
            options.Add((9, $"放弃{pending.Summary}并{(update ? "更新" : "退出")}", false));
        options.Add((11, "取消", false));
        Host.ShowMenu(options, choice =>
        {
            if (choice == 7) Shell?.Open("video");
            else if (choice == 4) Shell?.Open("wordbook");
            else if (choice == 9 && pending.CanDiscard(PendingItems)) Finish();
        });
    }

    // 主窗口和托盘退出时在原 UI 线程主动释放所有权，更新后的进程无需等待系统回收旧句柄
    private static void ReleaseInstance()
    {
        if (single is not { } handle) return;
        single = null;
        handle.ReleaseMutex();
        handle.Dispose();
    }

    // Quit 真正退出：注销快捷键、移除托盘、关闭桥接与全部窗口；有已下载好的新版本时交给安装步骤，在退出后安装
    internal static void Quit()
    {
        UpdateService.ApplyOnExit();
        BrowserBridge.Stop(); LiveTranslation.Stop(); LiveCaptionMode.Stop(); Hotkeys.UnregisterAll(); Host.WatchClipboard(false); Host.RemoveTray(); CodexBridge.Stop();
        Ball?.Close(); Shell?.Quit();
        ReleaseInstance();
        Current.Exit();
        Environment.Exit(0);   // 隐藏复用的框选层、浮动卡片会拦下关闭以便复用，这里确保进程真正结束，不留后台残留
    }

    // ApplyTheme 用户切换主题后刷新已打开的主窗口、托盘菜单及复用浮动窗口
    internal static void ApplyTheme()
    {
        Theme.Apply(Shell?.Content as FrameworkElement);
        Shell?.RebuildPages();
        Host?.RefreshMenuTheme();
        UI.ResultCard.RefreshTheme();
        Theme.NotifyChanged();
    }

    // Trace 记录启动步骤与耗时，排查启动卡在哪一步
    private static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    internal static void Trace(string step) { try { File.AppendAllText(Path.Combine(AppPaths.DataDir, "startup.log"), $"[{clock.ElapsedMilliseconds,6} ms] {step}" + Environment.NewLine); } catch { } }

    internal static void Log(Exception? error)
    {
        try { File.AppendAllText(Path.Combine(AppPaths.DataDir, "error.log"), $"[{DateTime.Now:O}] {error}\n"); } catch { }
    }
}
