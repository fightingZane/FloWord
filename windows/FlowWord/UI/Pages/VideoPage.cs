using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace FlowWord.UI.Pages;

// VideoPage 「视频字幕」功能页：悬浮球、四档字幕来源运行状态与修复动作、听写模式、最近捕获的字幕句
// 常用开关通过 FeatureOptions 与「设置 → 功能选项」双向同步
internal sealed partial class VideoPage : AppPage
{
    private readonly StackPanel root = Ui.Stack(14);
    private readonly StackPanel installFailure = new() { Visibility = Visibility.Collapsed };
    private readonly StackPanel statusCard = Ui.Stack(8);
    private readonly StackPanel recent = Ui.Stack(6);
    private readonly Button liveToggle, stream;
    private readonly Expander connections;
    private readonly TextBlock info = Ui.Body2("");
    private readonly DirectionPicker languages = new("native.captionDirection", "视频字幕", compact: true);
    private CancellationTokenSource? installing;
    private readonly ComboBox source = new() { MinWidth = 148 };
    private int recentVersion;
    private Action? bridgeHandler;
    private Action<JsonObject>? settingsHandler;
    private Action<JsonObject>? engineHandler;

    public VideoPage()
    {
        NavigationCacheMode = NavigationCacheMode.Enabled;

        root.Children.Add(Ui.WithAction(Ui.Title("视频字幕"), Theme.Picker()));
        liveToggle = Ui.Button("仅听写原文", "\uE90A", async () => { await LiveCaptionMode.Toggle(); RefreshStatus(); });
        var player = FeatureOptions.ShortcutLink("toggle-playback", "暂停 / 继续");
        var replay = FeatureOptions.ShortcutLink("repeat-sentence", "重听本句");
        source.Items.Add("电脑声音转文字");
        source.Items.Add("字幕文件");
        source.SelectedIndex = 0;
        Ui.AutomationName(source, "实时翻译来源");
        stream = Ui.Button("开始实时翻译", "\uE768", () => _ = StartOrInstall(), accent: true);
        languages.Root.Width = 300;
        source.SelectionChanged += (_, _) => RefreshControls();
        var intro = Ui.Stack(10, Ui.Subtitle("悬浮双语字幕"), info,
            Ui.Wrap(8, source, languages.Root, stream),
            Ui.Caption("只在本机识别所选设备的播放声音。联网翻译会发送字幕文字，可能计费。"));
        root.Children.Add(Ui.FeatureCard(StudyScene.WithArt(intro, 156), 20));
        root.Children.Add(installFailure);
        root.Children.Add(AudioOptions());
        var cinema = FeatureOptions.BoundToggle(LiveTranslation.CinemaKey, () => App.Settings.Flag(LiveTranslation.CinemaKey),
            on => App.Settings.Set(LiveTranslation.CinemaKey, JsonValue.Create(on)), "电影字幕");
        var font = FeatureOptions.BoundCombo(LiveTranslation.SizeKey, () => LiveTranslation.Size.ToString(),
            value => App.Settings.Set(LiveTranslation.SizeKey, JsonValue.Create(value)), "字幕字号", 96,
            ("16", "16"), ("18", "18"), ("20", "20"), ("22", "22"), ("24", "24"), ("28", "28"), ("32", "32"));
        root.Children.Add(Ui.Fold("字幕外观", Ui.Stack(6,
            Ui.SettingRow("\uE714", "电影字幕", "半透明深底、白字投影、紧凑行距。悬浮条的不透明度按风格分别记忆。", cinema),
            Ui.SettingRow("\uE8D2", "译文字号", "原文同步缩放", font))));
        root.Children.Add(Ui.Wrap(8, Ui.Strong("点悬浮球暂停查词", 15), player, replay));
        var region = Ui.Button("框选字幕位置", "\uE8B3", () => _ = App.Subtitles.PickRegionFromMenu());
        var more = Ui.Link("全部选项", () => App.Shell?.Open("settings", "features:video"));
        Ui.AutomationName(more, "视频字幕全部选项");
        var corrections = new CaptionCorrections();
        root.Children.Add(Ui.Wrap(10, liveToggle, region, Ui.Link("字幕纠错", corrections.Toggle), more));
        root.Children.Add(corrections.Root);
        var record = new CheckBox { Content = "本次保留字幕供导出", IsChecked = LiveTranslation.KeepTranscript };
        var export = Ui.Button("导出 TXT / SRT", click: () => _ = LiveTranslation.Export());
        var drop = Ui.Caption("从勾选起记录文字，语音时间为估算。停止后仍可导出，退出应用后清空。");
        var finished = Ui.Stack(6);
        void ShowTranscript()
        {
            record.IsChecked = LiveTranslation.KeepTranscript;
            export.Visibility = drop.Visibility = LiveTranslation.KeepTranscript ? Visibility.Visible : Visibility.Collapsed;
            finished.Children.Clear();
            if (LiveTranslation.Finished.Count == 0) return;
            finished.Children.Add(Ui.Strong("可导出的字幕", 15));
            foreach (var item in LiveTranslation.Finished)
            {
                var remove = Ui.IconButton("\uE74D", "移除这份记录", () => { }, 14);
                var confirm = new Flyout();
                confirm.Content = Ui.Stack(8, Ui.Body2("移除这份字幕记录？已导出的文件不受影响。"),
                    Ui.Button("确认移除", click: () => { confirm.Hide(); LiveTranslation.Forget(item); }));
                remove.Flyout = confirm;
                var label = Ui.Stack(2, Ui.Strong($"{item.Started:MM/dd HH:mm:ss}  ·  {item.Count} 句", 14),
                    Ui.Caption(item.Unsaved ? "尚未导出 · 退出应用前请保存" : "已导出 · 仍可另存其他格式"));
                var save = Ui.Button("导出", "\uE74E", () => _ = LiveTranslation.Export(item), accent: item.Unsaved);
                finished.Children.Add(Ui.Card(Ui.WithAction(label, Ui.Row(6, save, remove)), 12));
            }
        }
        record.Click += (_, _) => LiveTranslation.Keep(record.IsChecked == true);
        root.Children.Add(Ui.Stack(2, Ui.Wrap(8, record, export), drop, finished));
        ShowTranscript();
        root.Children.Add(Ui.Stack(8, Ui.Strong("最近字幕", 16), recent));
        var rows = FeatureOptions.VideoRows(full: false);
        root.Children.Add(rows[0]);
        var switches = Ui.Stack(8);
        foreach (var row in rows.Skip(1)) switches.Children.Add(row);
        root.Children.Add(Ui.Fold("悬浮球与播放器设置", switches));
        connections = Ui.Fold("字幕来源与连接状态", statusCard);
        root.Children.Add(connections);

        Content = Ui.PageScroll(root, 880);


        bridgeHandler = () => DispatcherQueue?.TryEnqueue(RefreshStatus);
        settingsHandler = patch =>
        {
            if (patch.ContainsKey("native.captionDirection"))
                DispatcherQueue.TryEnqueue(() => languages.Set(TextDirection.Read("native.captionDirection")));
            if (patch.ContainsKey("native.subtitle") || patch.ContainsKey("native.subtitleRegions") || patch.ContainsKey("flowword.onlineTranslation.v1"))
                DispatcherQueue.TryEnqueue(RefreshStatus);
        };
        engineHandler = value => { if (value["message"]?["type"]?.ToString() == "FLOWWORD_DESKTOP_HISTORY_CHANGED") DispatcherQueue?.TryEnqueue(() => _ = RefreshRecent()); };

        Loaded += (_, _) =>
        {
            languages.Set(TextDirection.Read("native.captionDirection"));
            LiveCaptionMode.Changed += RefreshStatus;
            LiveTranslation.Changed += RefreshStatus;
            LiveTranslation.RecordsChanged += ShowTranscript;
            ShowTranscript();
            BrowserBridge.StatusChanged += bridgeHandler;
            App.Settings.Changed += settingsHandler;
            App.Engine.Event += engineHandler;
            RefreshStatus();
            _ = RefreshRecent();
        };
        Unloaded += (_, _) =>
        {
            LiveCaptionMode.Changed -= RefreshStatus;
            LiveTranslation.Changed -= RefreshStatus;
            LiveTranslation.RecordsChanged -= ShowTranscript;
            BrowserBridge.StatusChanged -= bridgeHandler;
            App.Settings.Changed -= settingsHandler;
            App.Engine.Event -= engineHandler;
        };
    }

    public override void Shown(object? parameter)
    {
        if (parameter is "web")
        {
            connections.IsExpanded = true;
            DispatcherQueue.TryEnqueue(() => { if (connections.IsLoaded) connections.StartBringIntoView(); });
        }
        if (parameter is "audio")
        {
            if (source.IsEnabled) source.SelectedIndex = 0;
            DispatcherQueue.TryEnqueue(() => { if (stream.IsLoaded) stream.StartBringIntoView(); });
        }
        RefreshStatus();
        _ = RefreshRecent();
    }

    private async Task StartOrInstall()
    {
        if (installing is not null) { installing.Cancel(); return; }
        if (LiveTranslation.Active || source.SelectedIndex == 1 || SpeechModel.Present)
        {
            await LiveTranslation.Toggle(source.SelectedIndex == 1, languages.Value);
            return;
        }
        installFailure.Visibility = Visibility.Collapsed;
        using var operation = installing = new CancellationTokenSource();
        RefreshControls();
        try
        {
            var progress = new Progress<int>(value =>
            {
                if (operation == installing) info.Text = $"下载本地语音模型 · {value}%";
            });
            await SpeechModel.Install(progress, operation.Token, useMirror.IsChecked == true);
            App.Shell?.Notice("模型已安装，点击「开始实时翻译」即可使用。", false);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception)
        {
            installFailure.Children.Clear();
            var mirror = useMirror.IsChecked != true;
            var retry = Ui.Button(mirror ? "改用 HF-Mirror 重试" : "改用官方源重试", click: async () =>
            {
                if (installing is not null || SpeechModel.Present || LiveTranslation.Active) return;
                useMirror.IsChecked = mirror;
                await StartOrInstall();
            });
            installFailure.Children.Add(Ui.Card(Ui.Stack(8, Ui.Strong("语音模型未能安装", 15),
                Ui.Body2("可换源重试，或导入已下载的模型。HF-Mirror 是第三方镜像，安装前会验证文件完整性。"),
                Ui.Wrap(8, retry, Ui.Button("导入本地文件", click: () => _ = ImportSpeechModel()))), 14));
            installFailure.Visibility = Visibility.Visible;
        }
        finally { installing = null; RefreshStatus(); }
    }

    private void RefreshControls()
    {
        bool active = LiveTranslation.Active, file = source.SelectedIndex == 1;
        if (SpeechModel.Present || active || file) installFailure.Visibility = Visibility.Collapsed;
        var needModel = !file && !active && !SpeechModel.Present;
        source.IsEnabled = !active && installing is null;
        useMirror.IsEnabled = needModel && installing is null;
        if (installing is null)
            info.Text = needModel ? "首次使用需安装 59.7 MB 模型，可展开下方选项导入本机文件或选择镜像。"
                : file ? "跟随当前字幕文件或选择本机字幕，按时间轴预译后两句。"
                : active ? "拖动字幕可移动，移入调语言和不透明度。停留后点词查义，点星收藏，再点练习。"
                : "本地识别已就绪。左边选说话的语言，右边选译文。";
        var label = installing is not null ? "取消下载" : needModel ? "安装语音模型" : active ? "停止实时翻译" : "开始实时翻译";
        var glyph = active || installing is not null ? "\uE71A" : needModel ? "\uE896" : "\uE768";
        stream.Content = Ui.Row(8, Ui.Icon(glyph, 15), Ui.Text(label));
        Ui.AutomationName(stream, label);
        liveToggle.IsEnabled = !active && SpeechModel.Present && installing is null;
        liveToggle.Content = Ui.Row(8, Ui.Icon("\uE90A", 16), Ui.Text(LiveCaptionMode.ManualActive ? "停止听写" : "仅听写原文"));
        Ui.AutomationName(liveToggle, LiveCaptionMode.ManualActive ? "停止听写" : "仅听写原文");
    }

    private void RefreshStatus()
    {
        statusCard.Children.Clear();
        RefreshControls();

        // 1. 浏览器扩展
        string extState;
        FrameworkElement extAction;
        if (BrowserBridge.HasConnectedClient)
        {
            extState = $"已连接 {BrowserBridge.ConnectedSummary} 里的 FloWord 扩展（整句与重读精确同步）";
            extAction = Ui.Caption("已就绪");
        }
        else if (!BrowserBridge.Enabled)
        {
            extState = "已关闭（浏览器视频将跳过扩展直接走本地字幕或画面识别）";
            extAction = Ui.Caption("已关闭");
        }
        else if (BrowserBridge.DiscoveredIds.Count == 0 && !BrowserBridge.IsRegistered)
        {
            extState = "还没在 Edge / Chrome 里找到 FloWord 扩展，安装后会自动连接";
            extAction = ExtensionSync.Available
                ? Ui.Button("安装浏览器扩展", "\uE774", () => _ = Onboarding.PrepareExtension())
                : Ui.Button("重新检测", "\uE72C", async () => { await Task.Run(BrowserBridge.RefreshRegistration); RefreshStatus(); });
        }
        else
        {
            extState = "已发现扩展并自动登记；打开浏览器中的视频页面后会自动连上";
            extAction = Ui.Button("重新检测", "\uE72C", async () => { await Task.Run(BrowserBridge.RefreshRegistration); RefreshStatus(); });
        }
        statusCard.Children.Add(StatusRow("\uE774", "1. 浏览器扩展", extState, extAction));

        // 2. 本地字幕文件
        var localOn = SubtitleFiles.Enabled;
        statusCard.Children.Add(StatusRow("\uE8E5", "2. 本地字幕文件",
            localOn ? "已开启 · 自动读取同目录 .srt / .vtt / .ass 与 MKV / MP4 内嵌轨道" : "已关闭",
            Ui.Caption(localOn ? "已开启" : "已关闭")));

        var liveState = LiveCaptionMode.Relaying ? "正在识别电脑播放的声音"
            : LiveCaptionMode.ManualActive ? "仅显示原文，不发送翻译"
            : LiveCaptionMode.Active ? "后台本地听写中"
            : SpeechModel.Present ? "Whisper Base · 多语言 · 不使用麦克风" : "未安装，可在上方选择电脑声音后下载";
        statusCard.Children.Add(StatusRow("\uE90A", "3. 本地语音识别", liveState,
            Ui.Caption(SpeechModel.Present ? "已安装" : "59.7 MB")));

        // 4. 画面识别兜底
        var regions = SubtitleController.RegionCount;
        var ocrState = regions > 0 ? $"已为 {regions} 个程序保存字幕位置" : "自动识别字幕区域（认不准时可框选一次按程序记住）";
        var ocrAction = regions > 0
            ? Ui.Row(6, Ui.Button("框选位置", null, () => _ = App.Subtitles.PickRegionFromMenu()), Ui.Button("恢复自动", null, async () => { await SubtitleController.ClearRegions(); RefreshStatus(); App.Shell?.Notice("已清除保存的字幕位置", false); }))
            : (FrameworkElement)Ui.Button("框选位置", null, () => _ = App.Subtitles.PickRegionFromMenu());
        statusCard.Children.Add(StatusRow("\uE8B3", "4. 画面识别兜底", ocrState, ocrAction));
    }

    private static Grid StatusRow(string glyph, string title, string detail, FrameworkElement right)
    {
        var grid = new Grid { ColumnSpacing = 12, Padding = new Thickness(8, 6, 8, 6) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = Ui.Icon(glyph, 16, Ui.Accent); icon.VerticalAlignment = VerticalAlignment.Center; grid.Children.Add(icon);
        var text = Ui.Stack(2, Ui.Strong(title, 13), Ui.Caption(detail)); Grid.SetColumn(text, 1); grid.Children.Add(text);
        right.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(right, 2); grid.Children.Add(right);
        return grid;
    }

    private async Task RefreshRecent()
    {
        var version = ++recentVersion;
        try
        {
            var history = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_HISTORY_LIST" });
            if (version != recentVersion || history["ok"]?.GetValue<bool>() != true) return;
            recent.Children.Clear();
            var items = (history["items"] as JsonArray)?.OfType<JsonObject>()
                .Where(item =>
                {
                    var kind = item["context"]?["source"]?["kind"]?.ToString();
                    var desktop = item["context"]?["source"]?["desktop"];
                    var method = desktop?["method"]?.ToString() ?? desktop?["entry"]?.ToString();
                    return kind == "video" || method is "subtitle" or "live-captions";
                })
                .Take(6).ToArray() ?? [];
            if (items.Length == 0)
            {
                recent.Children.Add(Ui.Body2("还没有视频字幕记录。在任何播放器或浏览器里点一下悬浮球暂停看译文，句子会出现在这里。"));
                return;
            }
            foreach (var item in items)
            {
                if (item["context"] is not JsonObject context) continue;
                var sentence = context["sentence"]?.ToString() ?? "";
                var title = context["title"]?.ToString() ?? context["url"]?.ToString() ?? "";
                if (context["source"]?["kind"]?.ToString() == "desktop") title = $"桌面 · {context["source"]?["desktop"]?["process"]}" + (title.Length > 0 ? " · " + title : "");
                var button = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(14, 10, 14, 10),
                    Content = Ui.Stack(2, Ui.Text(RecentLearning.Preview(sentence), 14, wrap: false),
                        Ui.Text(RecentLearning.Preview(title, 42), 12, null, Ui.Secondary, false)),
                };
                button.Click += async (_, _) => await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_CONTINUE_SOURCE", ["source"] = context.DeepClone() });
                recent.Children.Add(button);
            }
        }
        catch { }
    }
}
