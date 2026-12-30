using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace FlowWord.UI.Pages;

// ScreenTextPage 「屏幕取词」功能页：框选翻译、剪贴板翻译、静默识别、全局划词与悬浮查词的入口、状态与常用开关
// 常用开关通过 FeatureOptions 与「设置 → 功能选项」双向同步
internal sealed class ScreenTextPage : AppPage
{
    private readonly StackPanel root = Ui.Stack(18);
    private readonly StackPanel statusCard = Ui.Stack(8);
    private Action<JsonObject>? settingsHandler;

    public ScreenTextPage()
    {
        NavigationCacheMode = NavigationCacheMode.Enabled;

        root.Children.Add(Ui.WithAction(Ui.Title("屏幕取词"), Theme.Picker()));
        var start = Ui.Button("开始框选翻译", "\uE7A8", () => _ = App.Capture.Start(hideMain: true), accent: true);
        start.Padding = new Thickness(18, 11, 18, 11);
        var key = new Button
        {
            Content = Ui.HotkeyBadge("capture"), Background = Ui.Subtle, BorderThickness = new Thickness(0),
            Padding = new Thickness(6, 5, 6, 5), CornerRadius = new CornerRadius(8),
        };
        ToolTipService.SetToolTip(key, "更改框选快捷键");
        Ui.AutomationName(key, "修改快捷键：框选翻译");
        key.Click += (_, _) => App.Shell?.Open("settings", "hotkeys");
        var title = Ui.Text("圈一句，点词就懂", 23, Microsoft.UI.Text.FontWeights.SemiBold);
        var hero = Ui.Stack(10, title, Ui.Body2("在任意窗口框住文字，点原文中的词就能查看用法。"), Ui.Wrap(6, start, key, AskCard.AskButton("框选提问", () => _ = App.Capture.Start(hideMain: true, ask: true), "框住文字直接提问，截图不上传")));
        root.Children.Add(Ui.FeatureCard(StudyScene.WithArt(hero, 254), 22));
        var clip = Ui.Button("翻译剪贴板", "\uE8C8", () => _ = ClipboardTools.Translate());
        var copy = Ui.Button("静默识别", "\uE8A4", () => _ = ClipboardTools.Recognize());
        ToolTipService.SetToolTip(copy, "仅提取文字并复制");
        var hover = Ui.Link("预览悬浮查词", () =>
        {
            Win32.GetCursorPos(out var point);
            GlobalText.TestHover("resilient", new Win32.RECT { Left = point.X, Right = point.X + 12, Top = point.Y, Bottom = point.Y + 12 });
        });
        root.Children.Add(Ui.Wrap(10, clip, copy, hover));
        root.Children.Add(Ui.Caption("框选时按 A 切换到提问。划词后按住 Shift 点「讲解」，可以自己写问题。"));
        root.Children.Add(new SenseChallenge().Element());

        var rows = FeatureOptions.ScreenTextRows(full: false);
        var more = Ui.Link("全部选项", () => App.Shell?.Open("settings", "features:screen"));
        Ui.AutomationName(more, "屏幕取词全部选项");
        root.Children.Add(Ui.WithAction(Ui.Strong("取词偏好", 16), more));
        root.Children.Add(rows[0]);
        var switches = Ui.Stack(8);
        foreach (var row in rows.Skip(1)) switches.Children.Add(row);
        switches.Children.Add(AskSettings.PageRow());
        switches.Children.Add(FeatureOptions.DisabledAppsCard());
        root.Children.Add(Ui.Fold("悬浮查词与自动翻译", switches));
        var shortcuts = Ui.Wrap(6, FeatureOptions.ShortcutLink("translate-clipboard", "翻译剪贴板"),
            FeatureOptions.ShortcutLink("silent-ocr", "静默识别"));
        root.Children.Add(Ui.Fold("识别状态与快捷键", Ui.Stack(10, shortcuts, statusCard)));
        Content = Ui.PageScroll(root, 880);

        settingsHandler = patch =>
        {
            if (patch.ContainsKey("native.text") || patch.ContainsKey("flowword.onlineTranslation.v1"))
                DispatcherQueue?.TryEnqueue(RefreshStatus);
        };
        Loaded += (_, _) => { App.Settings.Changed += settingsHandler; RefreshStatus(); };
        Unloaded += (_, _) => { App.Settings.Changed -= settingsHandler; };
    }

    public override void Shown(object? parameter) => RefreshStatus();

    private void RefreshStatus()
    {
        statusCard.Children.Clear();

        var ocrDetail = OcrService.HasEnglish
            ? "Windows 英文识别器已就绪（支持保留段落、列表层级与代码行）"
            : $"当前使用 Windows「{OcrService.EngineLanguage}」识别器并自动用随包英文复核；安装英文语言包后小字更准";
        FrameworkElement ocrAction = OcrService.HasEnglish
            ? Ui.Caption("已就绪")
            : Ui.Button("打开语言设置", "\uE774", () => _ = Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:regionlanguage")));
        statusCard.Children.Add(StatusRow("\uE8D2", "本机文字识别（OCR）", ocrDetail, ocrAction));

        var paused = GlobalText.Paused;
        var globalDetail = paused
            ? "已临时暂停划词与悬浮查词"
            : $"划词：{(GlobalText.SelectionOn ? "已开启" : "已关闭")} · 悬浮查词：{GlobalText.HoverMode switch { "ctrl" => "按住 Ctrl", "shift" => "按住 Shift", "off" => "已关闭", _ => "鼠标悬停" }}";
        var pauseBtn = Ui.Button(paused ? "恢复取词" : "暂停 1 小时", null, async () =>
        {
            await GlobalText.Set("pausedUntil", paused ? 0 : DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeMilliseconds());
            RefreshStatus();
        });
        statusCard.Children.Add(StatusRow("\uE8C1", "全局划词与悬浮查词", globalDetail, pauseBtn));

        var online = App.Settings.Flag("flowword.onlineTranslation.v1");
        FrameworkElement onlineAction = online
            ? Ui.Button("翻译服务设置", null, () => App.Shell?.Open("settings", "model"))
            : Ui.Button("开启联网翻译", null, async () =>
            {
                await App.Settings.Set("flowword.onlineTranslation.v1", true);
                App.Engine.Broadcast(new JsonObject { ["storage"] = new JsonObject { ["flowword.onlineTranslation.v1"] = true } }, App.Settings);
                RefreshStatus();
            });
        statusCard.Children.Add(StatusRow("\uE774", "联网翻译", online ? "已开启 · 框选长文将自动按段落对照翻译" : "未开启 · 现在只做本机识别与离线查词", onlineAction));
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
}
