using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FlowWord.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace FlowWord.UI;

// 一个设备只有一个本地听写会话。独立听写、悬浮翻译和后台取句共用引擎，不再读取系统字幕窗口。
internal static class LiveCaptionMode
{
    public sealed record Entry(string Text, double? Start, double? End, DateTimeOffset CapturedAt);

    private static CancellationTokenSource? running, autoWatcher;
    private static CaptionStrip? strip;
    private static bool hitThrough, showStrip;
    private static readonly List<Entry> history = new();
    private static Entry? partial;
    private static Action<SpeechLine>? relay;
    private static Action<string>? notify;
    private static string language = TextDirection.Auto;

    public static bool Active => running is not null;
    public static bool ManualActive => Active && showStrip;
    public static bool ClickThrough => hitThrough;
    internal static bool Relaying => relay is not null;
    public static event Action? Changed;

    // 旧的系统字幕开关不授权本地回环采集。后台功能独立选择，默认关闭，绝不自动连接翻译服务。
    public static bool AutoBackground => (App.Settings.Get("native.subtitle") as JsonObject)?["autoLocalSpeech"]?.GetValue<bool>() == true;

    public static void SyncAutoBackground()
    {
        if (!AutoBackground || TestHooks.Enabled)
        {
            var old = autoWatcher;
            autoWatcher = null;
            old?.Cancel();
            if (Active && !showStrip && !Relaying) Stop(keepAutoWatcher: true);
            return;
        }
        if (autoWatcher is not null) return;
        autoWatcher = new CancellationTokenSource();
        _ = WatchMedia(autoWatcher);
    }

    private static async Task WatchMedia(CancellationTokenSource watch)
    {
        var idle = 0;
        try
        {
            while (!watch.IsCancellationRequested)
            {
                await Task.Delay(1500, watch.Token);
                if (Relaying || ManualActive || LiveTranslation.Active || !SpeechModel.Present) continue;
                var playing = await MediaControl.AnyPlayingAsync();
                if (watch != autoWatcher || Relaying || ManualActive || LiveTranslation.Active) continue;
                if (playing)
                {
                    idle = 0;
                    if (!Active) StartLocal(TextDirection.Read("native.captionDirection").Source);
                }
                else if (Active && ++idle >= 4) Stop(keepAutoWatcher: true);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { App.Log(error); }
        finally
        {
            if (watch == autoWatcher) autoWatcher = null;
            watch.Dispose();
        }
    }

    internal static void Attach(string source, Action<SpeechLine> accept, Action<string> status)
    {
        showStrip = false;
        strip?.Hide();
        relay = accept;
        notify = status;
        StartLocal(source);
    }

    internal static bool ChangeSource(string source)
    {
        if (!Relaying || source == language) return false;
        StartLocal(source);
        return true;
    }

    public static Task Toggle()
    {
        if (ManualActive) { Stop(keepAutoWatcher: true); return Task.CompletedTask; }
        if (!SpeechModel.Present)
        {
            App.Shell?.Open("video");
            App.Shell?.Notice("请先在视频字幕页安装本地语音模型。", true);
            return Task.CompletedTask;
        }
        if (LiveTranslation.Active) LiveTranslation.Stop();
        showStrip = true;
        strip ??= new CaptionStrip();
        strip.SetText("正在载入本地语音模型…");
        strip.SetClickThrough(hitThrough);
        StartLocal(TextDirection.Read("native.captionDirection").Source);
        return Task.CompletedTask;
    }

    private static void FollowPreference(JsonObject patch)
    {
        if (!Active || Relaying || !patch.ContainsKey("native.captionDirection")) return;
        var source = TextDirection.Read("native.captionDirection").Source;
        if (source == language) return;
        if (showStrip) strip?.SetText("正在切换识别语言…");
        StartLocal(source);
    }

    private static void StartLocal(string source)
    {
        var ui = DispatcherQueue.GetForCurrentThread();
        running?.Cancel();
        var run = running = new CancellationTokenSource();
        language = source;
        history.Clear();
        partial = null;
        App.Settings.Changed -= FollowPreference;
        if (!Relaying) App.Settings.Changed += FollowPreference;
        TestHooks.ResetSpeechStats();
        Changed?.Invoke();

        void OnUi(Action action) => ui.TryEnqueue(() =>
        {
            if (running == run && !run.IsCancellationRequested) action();
        });
        _ = Task.Run(async () =>
        {
            string? failure = null;
            try
            {
                await LocalSpeech.Listen(source,
                    line => OnUi(() => _ = Received(run, line)),
                    message => OnUi(() =>
                    {
                        notify?.Invoke(message);
                        if (showStrip) strip?.SetText(message);
                    }),
                    TestHooks.Enabled ? TestHooks.FeedSpeech : PlaybackAudio.Read, run.Token);
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) { }
            catch (Exception error)
            {
                failure = error switch
                {
                    InvalidDataException or FileNotFoundException or DirectoryNotFoundException => "本地语音模型缺失或损坏，请在视频字幕页重新安装。",
                    NotSupportedException => "当前音频格式不受支持，请将播放设备切换至 44.1 或 48 kHz。",
                    _ when error.GetBaseException() is DllNotFoundException or BadImageFormatException => "无法加载本地识别组件，请确认已完整解压 x64 程序。",
                    _ => "无法启动本地听写，请检查所选播放设备和语音模型。",
                };
                // 不在日志里记录音频、识别文字或设备名称。
                App.Trace("local speech failed: " + error.GetType().Name);
            }
            finally
            {
                ui.TryEnqueue(() =>
                {
                    if (running == run)
                    {
                        var background = !showStrip && !Relaying;
                        Stop(keepAutoWatcher: !background);
                        if (failure is not null)
                        {
                            TestHooks.NoteSpeechFailure(failure);
                            App.Shell?.Notice(failure, true);
                            if (!TestHooks.Enabled) App.Host.Balloon("本地听写", failure);
                        }
                    }
                    run.Dispose();
                });
            }
        });
    }

    private static async Task Received(CancellationTokenSource run, SpeechLine line)
    {
        var stamp = DateTimeOffset.UtcNow;
        TestHooks.NoteSpeech(line);
        var replacements = new SpeechCorrections(App.Settings.Get(SpeechCorrections.Key));
        line = line with { Text = replacements.Apply(line.Text) };
        relay?.Invoke(line);
        if (showStrip) strip?.SetText(line.Text);
        // 按原句进入悬浮球时仍能重读。识别不会等待播放器进度。
        var end = TestHooks.Enabled ? null : await MediaControl.ActivePositionAsync();
        if (running != run || run.IsCancellationRequested) return;
        var adjusted = end.HasValue ? Math.Max(0, end.Value - line.InferenceMs / 1000d) : (double?)null;
        Remember(line.Text, adjusted, line.AudioMs / 1000d, line.Final, stamp);
    }

    private static void Remember(string text, double? end, double duration, bool final, DateTimeOffset stamp)
    {
        if (partial?.CapturedAt > stamp || history.LastOrDefault()?.CapturedAt > stamp) return;
        var entry = new Entry(text, end is { } pos ? Math.Max(0, pos - duration) : null, end, stamp);
        if (!final) { partial = entry; return; }
        partial = null;
        history.Add(entry);
        if (history.Count > 32) history.RemoveAt(0);
    }

    public static (List<Entry> Entries, int ActiveIndex)? TrySnapshot(double? clickMediaTime, bool requireFresh)
    {
        var now = DateTimeOffset.UtcNow;
        var list = history.ToList();
        if (partial is { } latest && (now - latest.CapturedAt).TotalSeconds <= 10)
            list.Add(latest.End is null && clickMediaTime is { } pos ? latest with { End = pos } : latest);
        if (list.Count == 0 || requireFresh && (now - list[^1].CapturedAt).TotalSeconds > 20) return null;
        return (list, list.Count - 1);
    }

    // 兼容原有按时间取句测试，生产输入由 Whisper 提供分段及时间。
    internal static string[] Finalized(string text) =>
        Regex.Matches(text, @"[^.!?。！？]+[.!?。！？]+").Select(match => match.Value.Trim()).ToArray();

    internal static void TestIngest(string text, double? end)
    {
        if (!TestHooks.Enabled) return;
        history.Clear();
        partial = null;
        foreach (var line in Finalized(text)) Remember(line, end, 2, true, DateTimeOffset.UtcNow);
        var last = CaptionTranslator.LastSpeech(text);
        if (last.Length > 0 && history.LastOrDefault()?.Text != last) Remember(last, end, 2, false, DateTimeOffset.UtcNow);
    }

    public static void Stop(bool keepAutoWatcher = false)
    {
        if (!keepAutoWatcher)
        {
            var watcher = autoWatcher;
            autoWatcher = null;
            watcher?.Cancel();
        }
        App.Settings.Changed -= FollowPreference;
        var run = running;
        running = null;
        run?.Cancel();
        showStrip = false;
        strip?.Hide();
        history.Clear(); partial = null;
        var wasRelaying = Relaying;
        relay = null; notify = null;
        if (wasRelaying && LiveTranslation.Active) LiveTranslation.Stop();
        Changed?.Invoke();
    }

    public static void ToggleClickThrough() { hitThrough = !hitThrough; strip?.SetClickThrough(hitThrough); }

    public static async Task<bool> OpenSentence(SubtitleController controller)
    {
        if (!ManualActive) return false;
        var snap = TrySnapshot(await MediaControl.ActivePositionAsync(), requireFresh: false);
        if (snap is { } data) await controller.PresentLive(data.Entries, data.ActiveIndex);
        else await controller.PresentLive((string?)null);
        return true;
    }

    private sealed class CaptionStrip : FloatWindow
    {
        private readonly TextBlock label = Ui.Text("", 17);
        private RectInt32? last;

        public CaptionStrip() : base($"{Brand.Name} 实时字幕", true, false)
        {
            var root = new Border { Child = label, Padding = new Thickness(18, 9, 18, 9), Background = Ui.Res("SolidBackgroundFillColorBaseBrush") };
            Theme.Apply(root);
            Theme.Changed += () => DispatcherQueue?.TryEnqueue(() => { Theme.Apply(root); root.Background = Ui.Res("SolidBackgroundFillColorBaseBrush"); });
            root.PointerPressed += (_, args) => { if (args.GetCurrentPoint(root).Properties.IsLeftButtonPressed) Win32.BeginDrag(Hwnd); };
            AppWindow.Changed += (_, args) => { if (IsOpen && args.DidPositionChange) last = new RectInt32(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height); };
            Content = root;
        }

        protected override void RequestClose() => Stop(keepAutoWatcher: true);

        public void SetText(string text)
        {
            label.Text = text;
            if (IsOpen) return;
            var (_, work, scale) = Win32.CursorMonitor();
            var width = Math.Min((int)(760 * scale), work.Width);
            var height = Math.Min((int)(110 * scale), work.Height);
            ShowAt(last ?? new RectInt32(work.Left + (work.Width - width) / 2, work.Bottom - height - (int)(18 * scale), width, height));
        }

        public void SetClickThrough(bool enabled)
        {
            const int transparent = 0x20;
            var styles = Win32.GetWindowLong(Hwnd, Win32.GWL_EXSTYLE);
            Win32.SetWindowLong(Hwnd, Win32.GWL_EXSTYLE, enabled ? styles | transparent | Win32.WS_EX_LAYERED : styles & ~(transparent | Win32.WS_EX_LAYERED));
            if (enabled) SetLayeredWindowAttributes(Hwnd, 0, 255, 2);
        }

        [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint color, byte alpha, uint flags);
    }
}
