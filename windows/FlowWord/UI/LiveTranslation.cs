using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using Windows.Storage.Pickers;

namespace FlowWord.UI;

// 独立的连续翻译会话不控制播放器，不写入查词历史。按钮、关闭窗口和程序退出共用 Stop。
internal static partial class LiveTranslation
{
    private static Strip? strip;
    private static CaptionTranslator? translator;
    private static CancellationTokenSource? session;
    private static Action<JsonObject>? settingsHandler;
    private static SubtitleFiles.Cue[] cues = [];
    private static int previousIndex = -1;
    private static int totalHits;
    internal static int HitCount => totalHits + (translator?.Reused ?? 0);
    internal static void ResetHitCount() => totalHits = -(translator?.Reused ?? 0);
    private static bool speech;
    private static long generation;
    private static readonly Stopwatch manual = new();
    private static double adjustment;
    private static string last = "";
    private static string detectedSpeech = TextDirection.Auto;
    private static int utterance = -1;
    private static bool speechFinal;
    private static string[] future = [];
    public static bool Active => session is not null;
    public static event Action? Changed;

    public static async Task Toggle(bool file, TextDirection? direction = null)
    {
        if (Active) { Stop(); return; }
        var attempt = ++generation;
        try
        {
            if (!file)
            {
                if (!SpeechModel.Present)
                {
                    App.Shell?.Notice("请先在视频字幕页安装本地语音模型。", true);
                    return;
                }
                Begin(true, "本地听写", direction);
                LiveCaptionMode.Attach(strip!.Direction.Source, AcceptLocalSpeech, message =>
                {
                    if (Active && speech) strip.Render("", "", message);
                });
                return;
            }

            if (App.Subtitles.LinkedTrack is { } linked)
            {
                BeginTimeline(linked.Track, linked.Session.GetPositionAsync);
                return;
            }
            var picker = new FileOpenPicker();
            foreach (var ext in new[] { ".srt", ".vtt", ".ass", ".ssa" }) picker.FileTypeFilter.Add(ext);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, App.ShellHandle);
            var picked = await picker.PickSingleFileAsync();
            if (picked is null || attempt != generation) return;
            var path = picked.Path;
            var track = await Task.Run(() => SubtitleFiles.LoadFile(path));
            if (attempt != generation) return;
            if (track?.Cues.Count is not > 0) { App.Shell?.Notice("没有读到带时间的字幕，请换一个字幕文件。", true); return; }
            var player = await MediaControl.CurrentTimeline();
            if (attempt != generation) return;
            Func<Task<double?>>? clock = MediaControl.Position(player) is null ? null : () => Task.FromResult(MediaControl.Position(player));
            BeginTimeline(track, clock);
        }
        catch (Exception error)
        {
            if (generation != attempt) return;
            Stop();
            App.Log(error);
            App.Shell?.Notice("无法开启实时翻译，请检查字幕来源。", true);
        }
    }

    private static void BeginTimeline(SubtitleFiles.Track track, Func<Task<double?>>? clock)
    {
        if (LiveCaptionMode.ManualActive) LiveCaptionMode.Stop(keepAutoWatcher: true);
        Begin(false, clock is null ? "手动同步" : "字幕文件");
        cues = track.Cues.OrderBy(x => x.Start).ToArray();
        adjustment = SubtitleFiles.GetOffset(track.SourcePath);
        if (clock is null) strip!.SetManual(true);
        _ = Follow(clock, session!.Token);
    }

    private static async Task Follow(Func<Task<double?>>? clock, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var position = clock is null ? manual.Elapsed.TotalSeconds : await clock();
                if (token.IsCancellationRequested) return;
                if (position is double seconds)
                {
                    Tick(seconds + adjustment);
                    if (clock is null) strip?.ShowTime(seconds + adjustment, manual.IsRunning);
                }
                else strip?.Render("", "", "播放器未提供进度，请检查播放状态");
                await Task.Delay(95, token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (token.IsCancellationRequested) return;
            App.Log(error);
            Stop();
            App.Shell?.Notice("播放器连接已中断，请重新开始。", true);
        }
    }

    private static void Tick(double seconds)
    {
        // 二分定位，拖进度条时不从头扫，也不补发跳过的句子。
        int lo = 0, hi = cues.Length;
        while (lo < hi)
        {
            var middle = lo + (hi - lo) / 2;
            if (cues[middle].Start <= seconds) lo = middle + 1;
            else hi = middle;
        }
        var index = lo > 0 && seconds < cues[lo - 1].End ? lo - 1 : ~lo;
        if (previousIndex == index) return;
        previousIndex = index;
        last = index >= 0 ? cues[index].Text : "";
        future = cues.Skip(lo).Take(2).Select(c => c.Text).ToArray();
        translator?.Show(last, strip!.Direction, future, newCue: true);
        if (index < 0) strip?.Render("", "", lo == cues.Length ? "字幕已结束" : "等待下一句");
    }

    private static void Begin(bool fromSpeech, string label, TextDirection? direction = null)
    {
        speech = fromSpeech;
        speechFinal = false;
        previousIndex = int.MinValue;
        adjustment = 0;
        var run = session = new CancellationTokenSource();
        elapsed.Restart();
        strip ??= new Strip();
        strip.SetDirection(direction ?? TextDirection.Read("native.captionDirection"));
        translator = new CaptionTranslator((pair, text, token, ahead) => pair.Translate(text, token, ahead), strip.Render);
        strip.SetManual(false);
        strip.Present(label);
        // 从窗口线程捕获队列。旧会话排队中的设置通知不能关闭或重设新字幕条。
        var dispatcher = strip.DispatcherQueue;
        settingsHandler = patch =>
        {
            void Apply()
            {
                if (session == run) OnSettingsChanged(patch);
            }
            if (dispatcher.HasThreadAccess) Apply();
            else dispatcher.TryEnqueue(Apply);
        };
        App.Settings.Changed += settingsHandler;
        Changed?.Invoke();
    }

    private static void OnSettingsChanged(JsonObject patch)
    {
        if (patch.ContainsKey(CinemaKey) || patch.ContainsKey(SizeKey)) strip?.ReloadStyle();
        if (patch.ContainsKey("flowword.onlineTranslation.v1") && !App.Settings.Flag("flowword.onlineTranslation.v1"))
        {
            Stop();
            return;
        }
        if (patch.ContainsKey("native.captionDirection") && strip is not null)
        {
            var value = TextDirection.Read("native.captionDirection");
            if (strip.Direction == value) return;
            strip.SetDirection(value);
            NewDirection();
        }
    }

    private static TextDirection CurrentDirection()
    {
        var choice = strip!.Direction;
        return speech && choice.Source == TextDirection.Auto && detectedSpeech != TextDirection.Auto
            ? choice with { Source = detectedSpeech } : choice;
    }

    private static void AcceptLocalSpeech(SpeechLine line)
    {
        if (!Active || !speech || string.IsNullOrWhiteSpace(line.Text)) return;
        if (utterance != line.Id)
        {
            utterance = line.Id;
            last = "";
        }
        detectedSpeech = TextDirection.Checked(line.Language);
        if (last == line.Text && !line.Final) return;
        last = line.Text;
        speechFinal = line.Final;
        speechEnd = Math.Max(0, elapsed.Elapsed.TotalSeconds - line.InferenceMs / 1000.0);
        speechStart = Math.Max(0, speechEnd - line.AudioMs / 1000.0);
        var pair = CurrentDirection().Resolve(last);
        if (pair.Source == pair.Target || (!App.Settings.Flag("flowword.onlineTranslation.v1") &&
            !(pair.ChineseSource && pair.ChineseTarget)))
        {
            translator!.Reset();
            strip!.Render(last, "", pair.Source == pair.Target ? "原文和译文语言相同" : "本机听写 · 可在设置中开启联网翻译");
            return;
        }
        translator!.Show(last, pair, partial: !line.Final);
        // 定稿有时与已显示的预览一致，不会再触发一次翻译回调。
        if (line.Final) strip!.CommitLine();
    }

    private static void NewDirection()
    {
        if (!Active) return;
        translator!.Reset();
        strip!.ClearHistory();
        if (speech && LiveCaptionMode.ChangeSource(strip!.Direction.Source))
        {
            last = "";
            detectedSpeech = TextDirection.Auto;
            utterance = -1;
            strip.Render("", "", "正在切换识别语言…");
            return;
        }
        if (last.Length > 0 || !speech) translator.Show(last, CurrentDirection(), future);
        else strip.Render("", "", "等待电脑播放声音");
    }

    public static void Stop()
    {
        generation++;
        var run = session;
        if (run is null) return;
        session = null;
        App.Settings.Changed -= settingsHandler;
        settingsHandler = null;
        run.Cancel();
        totalHits = HitCount;
        translator?.Dispose();
        translator = null;
        run.Dispose();
        if (speech && LiveCaptionMode.Relaying) LiveCaptionMode.Stop(keepAutoWatcher: true);
        detectedSpeech = TextDirection.Auto; utterance = -1;
        strip?.Clear();
        manual.Reset();
        elapsed.Reset();
        Keep(false);
        last = "";
        cues = []; future = [];
        speech = false;
        Changed?.Invoke();
    }

    // 测试仅注入已转写的文字或合成轨道，不启动系统听写，不连接真实播放器。
    internal static JsonObject TestAction(JsonObject command)
    {
        var timer = Stopwatch.StartNew();
        switch (command["action"]?.ToString())
        {
            case "voice": Stop(); Begin(true, "电脑声音"); break;
            case "line": AcceptLocalSpeech(new SpeechLine(CaptionTranslator.LastSpeech(command["text"]?.ToString() ?? ""), "auto", true, 0, 0, 0)); break;
            case "timeline":
                Stop(); Begin(false, "字幕文件");
                cues = SubtitleFiles.ParseSrt(command["srt"]!.ToString()).ToArray();
                break;
            case "tick": Tick((double)command["position"]!); break;
            case "stop": Stop(); break;
        }
        var state = strip?.Inspect(command) ?? new JsonObject();
        state["ok"] = true;
        state["active"] = Active;
        state["tipHidden"] = App.Shell?.SearchTipHidden;
        state["requests"] = translator?.Started;
        state["reused"] = translator?.Reused;
        state["cancelled"] = translator?.Cancelled;
        state["dispatchMs"] = timer.Elapsed.TotalMilliseconds;
        state["speech"] = TestHooks.SpeechStats();
        return state;
    }

    private sealed partial class Strip : FloatWindow
    {
        private readonly DirectionPicker direction = new("native.captionDirection", "实时字幕", compact: true);
        private readonly TextBlock source = Ui.Text("", 16);
        private readonly TextBlock translated = Ui.Strong("", 22);
        private readonly TextBlock status = Ui.Caption("");
        private readonly TextBlock opacityLabel = Ui.Caption("");
        private readonly Slider opacity = new() { Minimum = 35, Maximum = 100, StepFrequency = 5, Width = 100, IsThumbToolTipEnabled = true };
        private readonly CaptionHistory history = new();
        private readonly Button back, hold, next, copy;
        private readonly Button play;
        private readonly ScrollViewer read;
        private int feedback;
        private readonly TextBlock clock = Ui.Caption("");
        private readonly FrameworkElement timing;
        private readonly Grid line = new() { ColumnSpacing = 12 };
        private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer idle;
        private bool hovering;
        private int fullHeight;
        private readonly Border background = new() { Padding = new Thickness(15, 8, 15, 12) };
        private RectInt32? lastPosition;
        private string caption = "";
        private CancellationTokenSource? saving;
        public TextDirection Direction => direction.Value;
        public void SetDirection(TextDirection value) => direction.Set(value);

        public Strip() : base("FloWord 实时翻译字幕", false, true)
        {
            direction.Input = () => history.Held ? history.Visible.Original : last;
            direction.Changed += _ => NewDirection();
            var grip = Ui.Row(7, Ui.Icon("\uE76F", 14), status);
            grip.MinWidth = 88;
            grip.VerticalAlignment = VerticalAlignment.Center;
            ToolTipService.SetToolTip(grip, "按住这里或字幕文字拖动");
            var close = Ui.IconButton("\uE711", "关闭实时字幕", Stop, 14);
            Ui.AutomationName(opacity, "字幕不透明度");
            opacity.Value = App.Settings.Get("native.captionOpacity") is JsonValue raw && raw.TryGetValue<int>(out var n) ? Math.Clamp(n,35,100) : 90;
            opacityLabel.MinWidth = 36;
            opacity.ValueChanged += (_, _) => { if (!configuring) ApplyOpacity(true); };
            back = Ui.IconButton("\uE72B", "上一句字幕", () => Step(-1), 14);
            next = Ui.IconButton("\uE72A", "下一句字幕", () => Step(1), 14);
            hold = Ui.IconButton("\uE769", "停留在这句", ToggleHold, 14);
            copy = Ui.IconButton("\uE8C8", "复制当前双语字幕", CopyVisible, 14);
            study = Ui.IconButton("\uE734", "收藏当前字幕", SaveOrPractice, 15);
            exportButton = Ui.IconButton("\uE74E", "导出本次字幕 TXT / SRT", () => _ = Export(owner: Hwnd), 14);
            UpdateExport();
            var tools = Ui.Row(2, back, hold, next, study, copy, exportButton, opacity, opacityLabel, close);
            var toolbar = Ui.WithAction(direction.Root, tools, 7);
            line.SizeChanged += (_, e) =>
            {
                bool small = e.NewSize.Width < 686;
                grip.MinWidth = small ? 20 : 84;
                status.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
                opacity.Width = small ? 60 : 90;
                opacityLabel.Visibility = e.NewSize.Width < 742 ? Visibility.Collapsed : Visibility.Visible;
            };
            opacityLabel.VerticalAlignment = VerticalAlignment.Center;
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.Children.Add(grip); Grid.SetColumn(toolbar, 1); line.Children.Add(toolbar);
            play = Ui.Button("开始计时", null, () =>
            {
                if (manual.IsRunning) manual.Stop(); else manual.Start();
                play!.Content = Ui.Text(manual.IsRunning ? "暂停计时" : "继续计时");
            });
            timing = Ui.Row(8, play, clock, Ui.Button("− 5 秒", null, () => adjustment = Math.Max(-manual.Elapsed.TotalSeconds, adjustment - 5)),
                Ui.Button("+ 5 秒", null, () => adjustment += 5));
            source.TextAlignment = translated.TextAlignment = TextAlignment.Center;
            words.Children.Add(SubtitleLine(source, sourceShadow));
            words.Children.Add(reading);
            words.Children.Add(SubtitleLine(translated, translationShadow));
            words.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            read = new ScrollViewer { Content = words, HorizontalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var layout = new Grid { RowSpacing = 6 };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition());
            layout.Children.Add(line); Grid.SetRow(timing, 1); layout.Children.Add(timing);
            Grid.SetRow(read, 2); layout.Children.Add(read);
            background.Child = layout;
            var canvas = new Grid();
            canvas.Children.Add(background);
            Content = canvas;
            idle = DispatcherQueue.CreateTimer();
            idle.IsRepeating = false;
            idle.Interval = TimeSpan.FromSeconds(2.1);
            idle.Tick += (_, _) =>
            {
                if (!IsOpen || hovering || history.Held) return;
                if (direction.IsOpen) { idle.Start(); return; }
                Controls(false);
            };
            background.PointerEntered += (_, _) => { hovering = true; idle.Stop(); Controls(true); };
            background.PointerExited += (_, e) =>
            {
                var p = e.GetCurrentPoint(background).Position;
                if (p.X >= 0 && p.Y >= 0 && p.X < background.ActualWidth && p.Y < background.ActualHeight) return;
                hovering = false;
                idle.Start();
            };
            background.KeyDown += (_, _) => { Controls(true); idle.Start(); };
            void Drag(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
            {
                if (!args.GetCurrentPoint(background).Properties.IsLeftButtonPressed) return;
                args.Handled = true;
                Win32.BeginDrag(Hwnd);
            }
            grip.PointerPressed += Drag;
            words.PointerPressed += (s, e) => { if (!history.Held) Drag(s, e); };
            background.KeyDown += (_, args) =>
            {
                if (args.Key != Windows.System.VirtualKey.Escape || direction.IsOpen) return;
                args.Handled = true;
                if (inspection?.CloseWord() == true) return;
                if (history.Held) ToggleHold(); else Stop();
            };
            AppWindow.Changed += (_, args) =>
            {
                if (IsOpen && !Placing && args.DidPositionChange)
                    lastPosition = new RectInt32(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
            };
            Theme.Changed += () => DispatcherQueue.TryEnqueue(() => StyleCaptions(IsOpen));
            ApplyTheme();
        }

        // 保持字幕底边固定。鼠标离开后收起工具栏，重新移入即可改语言和不透明度。
        private void Controls(bool visible)
        {
            if (!IsOpen || (line.Visibility == Visibility.Visible) == visible) return;
            var at = AppWindow.Position;
            var size = AppWindow.Size;
            var (_, area, scale) = Win32.MonitorAt(new Win32.POINT { X = at.X + size.Width / 2, Y = at.Y + 12 });
            if (!visible) fullHeight = size.Height;
            var height = visible ? fullHeight : Math.Max((int)((cinema ? 74 : 86) * scale), size.Height - (int)Math.Round((line.ActualHeight + 6) * scale));
            height = Math.Min(area.Height, height);
            line.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            var top = Math.Clamp(at.Y + size.Height - height, area.Top, area.Bottom - height);
            Placing = true;
            try { AppWindow.MoveAndResize(new RectInt32(at.X, top, size.Width, height)); }
            finally { Placing = false; }
        }

        public void ReloadStyle() => StyleCaptions(true);

        private void ApplyTheme()
        {
            if (cinema)
            {
                background.RequestedTheme = ElementTheme.Dark;
                background.Background = Theme.Paint("#101116");
                source.Foreground = Theme.Paint("#E1E6F0");
                translated.Foreground = Theme.Paint("#FFFFFF");
                status.Foreground = opacityLabel.Foreground = clock.Foreground = Theme.Paint("#D4D8DD");
                return;
            }
            Theme.Apply(background);
            background.Background = Ui.Res("SolidBackgroundFillColorBaseBrush");
            source.Foreground = Ui.Res("TextFillColorPrimaryBrush");
            translated.Foreground = Ui.Accent;
            status.Foreground = opacityLabel.Foreground = clock.Foreground = Ui.Secondary;
        }

        public void SetManual(bool manualMode)
        {
            timing.Visibility = manualMode ? Visibility.Visible : Visibility.Collapsed;
            play.Content = Ui.Text("开始计时");
        }
        public void ShowTime(double position, bool playing) => clock.Text = (playing ? "" : "已暂停  ") + TimeSpan.FromSeconds(Math.Max(0,position)).ToString(@"hh\:mm\:ss");

        public void Present(string label)
        {
            ClearHistory();
            UpdateExport();
            caption = label;
            line.Visibility = Visibility.Visible;
            StyleCaptions(false);
            hovering = false;
            var (_, area, scale) = lastPosition is { } lastRect
                ? Win32.MonitorAt(new Win32.POINT { X = lastRect.X + lastRect.Width / 2, Y = lastRect.Y + 20 })
                : Win32.CursorMonitor();
            var width = Math.Min(area.Width, Math.Max((int)(580 * scale), lastPosition?.Width ?? (int)(800 * scale)));
            var height = Math.Min(area.Height, (int)(PreferredHeight * scale));
            var x = Math.Clamp(lastPosition?.X ?? area.Left + (area.Width - width) / 2, area.Left, area.Right - width);
            var y = Math.Clamp(lastPosition?.Y ?? area.Bottom - height - (int)(24 * scale), area.Top, area.Bottom - height);
            Render("", "", speech ? "正在载入本地语音模型…" : "等待字幕");
            ShowAt(new RectInt32(x, y, width, height));
            ApplyOpacity(false);
            idle.Start();
        }

        public void Render(string text, string result, string hint)
        {
            var pair = CurrentDirection().Resolve(text);
            double? seconds = !speech && previousIndex >= 0 && previousIndex < cues.Length ? cues[previousIndex].Start : null;
            history.Receive(text, result, hint, !speech || speechFinal, new(pair.Source, pair.Target, speech, seconds));
            Collect();
            CheckLateTranslation();
            PaintCaption();
        }

        public void CommitLine() { history.Commit(); Collect(); PaintCaption(); }
        public void ClearHistory()
        {
            feedback++;
            history.Clear();
            shelf.Active?.NewDirection();
            ClearStudy();
            PaintCaption();
        }

        private void Step(int by)
        {
            history.Step(by);
            PaintCaption();
        }

        private void ToggleHold()
        {
            history.Toggle();
            PaintCaption();
            if (!history.Held) idle.Start();
        }

        private void PaintCaption()
        {
            var item = history.Visible;
            // 通过键盘或辅助功能进入回看时，指针可能已离开悬浮窗。
            if (history.Held) { idle.Stop(); Controls(true); }
            PaintStudy(item);
            UpdateInspection(item);
            if (source.Text != item.Original)
            {
                source.Text = item.Original;
                read.ChangeView(null, 0, null, true);
            }
            translated.Text = item.Translation.Length > 0 ? item.Translation : item.Hint;
            Shadows();
            direction.Preview(item.Original, item.Origin.Source ?? TextDirection.Auto);
            ToolTipService.SetToolTip(translated, item.Hint.Length > 0 && item.Translation.Length > 0 ? item.Hint : null);
            back.IsEnabled = history.CanGoBack;
            next.IsEnabled = history.CanGoForward;
            next.Visibility = history.Held ? Visibility.Visible : Visibility.Collapsed;
            copy.IsEnabled = hold.IsEnabled = item.Original.Length > 0;
            var name = history.Held ? "回到实时" : "停留在这句";
            if (hold.Tag as string != name)
            {
                hold.Tag = name;
                hold.Content = history.Held ? Ui.Text(name, 13, null, Ui.Accent) : Ui.Icon("\uE769", 14);
                Ui.AutomationName(hold, name);
                ToolTipService.SetToolTip(hold, name);
            }
        }

        private async void CopyVisible()
        {
            var value = history.Visible.CopyText;
            if (value.Length == 0) return;
            var id = ++feedback;
            try
            {
                ClipboardGrab.WriteText(value);
                copy.Content = Ui.Icon("\uE73E", 14, Ui.Accent);
            }
            catch (Exception) { App.Shell?.Notice("剪贴板暂时不可用，请重试", true); return; }
            await Task.Delay(1150);
            if (feedback == id) copy.Content = Ui.Icon("\uE8C8", 14);
        }

        private async void ApplyOpacity(bool persist)
        {
            var value = (int)Math.Round(opacity.Value);
            opacityLabel.Text = value + "%";
            Win32.SetWindowLong(Hwnd, Win32.GWL_EXSTYLE, Win32.GetWindowLong(Hwnd, Win32.GWL_EXSTYLE) | Win32.WS_EX_LAYERED);
            SetLayeredWindowAttributes(Hwnd, 0, (byte)Math.Round(value * 2.55), 2);
            if (!persist) return;
            var opacityKey = OpacityKey;
            saving?.Cancel();
            using var update = saving = new CancellationTokenSource();
            try { await Task.Delay(200, update.Token); await App.Settings.Set(opacityKey, JsonValue.Create(value)); }
            catch (OperationCanceledException) { }
            catch (Exception) { App.Shell?.Notice("未能保存字幕不透明度", true); }
            finally { if (saving == update) saving = null; }
        }

        internal JsonObject Inspect(JsonObject command)
        {
            if (command["controls"] is { } show) Controls((bool)show);
            if (command["target"] is { } target) direction.TestSelection(command["source"]?.ToString() ?? "auto", target.ToString());
            if (command["opacity"] is { } level) opacity.Value = (double)level;
            if (command["step"] is { } delta) AppWindow.Move(new PointInt32(AppWindow.Position.X + (int)delta, AppWindow.Position.Y));
            _ = GetLayeredWindowAttributes(Hwnd, out _, out byte alpha, out _);
            return new JsonObject
            {
                ["original"] = source.Text, ["translation"] = translated.Text, ["x"] = AppWindow.Position.X,
                ["held"] = history.Held, ["savedLines"] = history.Count, ["copyText"] = history.Visible.CopyText,
                ["seconds"] = history.Visible.Origin.Seconds, ["studyCount"] = favorites.Count,
                ["controls"] = line.Visibility == Visibility.Visible, ["height"] = AppWindow.Size.Height,
                ["alpha"] = (int)alpha, ["direction"] = direction.Value.ToJson(), ["visible"] = IsOpen,
            };
        }
        [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint key, out byte alpha, out uint flags);

        protected override void RequestClose() => Stop();
        public void Clear() { idle.Stop(); ClearHistory(); Hide(); compactHeight = 0; copy.Content = Ui.Icon("\uE8C8", 14); }
        [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte alpha, uint flags);
    }
}
