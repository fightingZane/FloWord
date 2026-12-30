using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI.Pages;

// HelpPage 使用帮助：用四个场景讲清楚怎么用，并列出全部快捷键；首次启动时的引导也引用这里的内容
internal sealed class HelpPage : AppPage
{
    public HelpPage()
    {
        var root = Ui.Stack(18, Ui.Title("1 分钟上手"), Ui.Body2("FloWord 常驻在后台：屏幕边上的蓝色悬浮球、托盘图标和快捷键都能随时叫出它，在任何程序里都能用。"));
        var capture = Ui.Body2("");
        void CaptureText()
        {
            var shortcut = App.Hotkeys.Shortcut("capture");
            var first = shortcut.Length == 0 ? "在悬浮球右键菜单选「框选翻译」。" : "按 " + Core.Hotkeys.Label(shortcut) + " 或在悬浮球右键菜单选「框选翻译」。";
            capture.Text = first + "在原文里直接点任意单词，蓝色短语也可以逐词点。先看本句义与句中作用，再看词典。Esc 先收起释义。";
        }
        void OnHotkeyChanged() => DispatcherQueue.TryEnqueue(CaptureText);
        Loaded += (_, _) => { CaptureText(); App.Hotkeys.Changed += OnHotkeyChanged; };
        Unloaded += (_, _) => App.Hotkeys.Changed -= OnHotkeyChanged;
        root.Children.Add(Step("1", "看视频：悬浮球当播放键兼字幕翻译", Ui.Body2("在任何播放器或网页（Edge、Chrome、B 站、YouTube、本地播放器）看带英文字幕的视频时，左键点一下悬浮球：播放中会暂停并弹出这一句字幕的原文、译文和重点表达；视频已暂停（无论谁停的）时点一下直接继续播放。停着时想先看译文，可在悬浮球右键菜单点「翻译这一句（保持暂停）」。"), ""));
        root.Children.Add(Step("2", "划词翻译、悬浮查词", Ui.Body2("在任何程序里选中英文（拖选或双击），松手处出现「翻译」按钮，点一下展开划词卡。鼠标在英文单词上停一下，旁边显示音标和释义，可直接加入单词本。两项都能在悬浮球右键的「更多选项」中开关。"), ""));
        root.Children.Add(Step("3", "框选翻译与原文问答", capture, ""));
        root.Children.Add(Step("4", "查词、收藏与复习", Ui.Body2("按 Ctrl + K 查词，点「加入单词本」收藏。复习时先读高亮词所在的原句，可换一句、句中填空、做语境选择或听写原句。空格揭晓，按 1–4 评分。按钮显示预计间隔，M 标记已掌握，Ctrl + Z 可撤销上条。缺少语境时点「补充例句」，一词多义时可单独改本句词义。回看错题、自由练习都不改复习计划。"), ""));
        root.Children.Add(Ui.Subtitle("按自己的习惯使用"));
        root.Children.Add(Ui.Body2("划词后点「讲解」直接查看解释。按住 Shift 再点可以自定义提问。英文朗读按钮左键听美音，右键听英音。"));
        root.Children.Add(Ui.Body2("点「框选提问」直接框住一块文字。普通框选时按 A 可以切换，Esc 取消。松手后输入问题，或直接回车讲解。截图只在本机识别。"));
        root.Children.Add(Ui.Wrap(8, Ui.Button("选主题和背景", null, () => App.Shell?.Open("settings", "appearance")),
            Ui.Button("修改快捷键", null, () => App.Shell?.Open("settings", "hotkeys"))));
        root.Children.Add(Ui.Subtitle("翻译与阅读"));
        root.Children.Add(Ui.Body2("查词页可独立选择和交换语言。中文默认译成主学语言，外语默认译成中文。查词历史支持搜原文、译文和语言，点星标即可收藏。需要跨次保留时勾选「退出后保留在本机」。"));
        root.Children.Add(Ui.Body2("在「视频字幕」选择电脑声音或字幕文件，再点「开始实时翻译」。按字幕文字拖动，移入显示语言和不透明度。电脑声音由本地 Whisper 识别，所选设备的播放声音均可能转写。展开「声音来源与本地模型」可选设备、看电平和导入模型。左侧选说话语言，右侧选译文。用箭头回看上一句，点「回到实时」跟上播放。停留后点词查义，点星收藏整句，再点亮星直接练。勾选「本次保留字幕供导出」后，可在悬浮条或停止后的「视频字幕」页另存 TXT 或 SRT。请在退出 FloWord 前导出。常听错的词可以在「字幕纠错」中改正。"));
        root.Children.Add(Ui.Body2("PDF 右上角的 Aa 可调字号、间距和原文对照。点「框选提问」在左侧拖出选区，或点右侧段落的星芒按钮提问。Alt + 点击可查词。Ctrl + F 搜索，方向键翻页。勾选「记住本文件」可保留译文和页码。选择「另存译文 PDF」后指定文件夹，原文件不变。纯图片页需要先识别文字。"));
        root.Children.Add(Ui.Subtitle("翻译服务"));
        root.Children.Add(Ui.Body2("划词后点「讲解」默认直接发送第一个常用问题。按住 Shift 点击可先选问题，也可以去设置里的 AI 讲解关闭直达。点词解析优先显示本地释义。已开启联网翻译并配置模型时，只发送所点词和所在句。可在「功能选项 → AI 讲解」关闭点词自动解析。"));
        root.Children.Add(Ui.Body2("联网翻译默认关闭，关闭时查词、识别、单词本和复习都能用。要翻译整句和标出重点表达，到「设置 → 翻译服务」开启联网翻译并填一个模型（DeepSeek、OpenAI 等），或用免费的 MyMemory 参考机译。"));
        root.Children.Add(Ui.Button("去配置翻译服务", "", () => App.Shell?.Open("settings", "model"), accent: true));
        root.Children.Add(Ui.Subtitle("快捷键"));
        root.Children.Add(Ui.Body2("Ctrl + K 开始查词，Alt + ← 和 Alt + → 来回看本次查询。\n重听键默认 Ctrl + R，加 Shift 慢放。若全局快捷键已占用，以听写框上方的提示为准。\n想练特定词句时，在单词本筛选后点「练习本页」，也可以按住 Ctrl 或 Shift 多选，再点「练习所选」。"));
        foreach (var (action, label) in new[] { ("capture", "框选屏幕翻译"), ("toggle-playback", "暂停 / 继续正在播放的视频"), ("repeat-sentence", "往回几秒重听这一句"), ("translate-clipboard", "翻译剪贴板"), ("silent-ocr", "静默识别并复制"), ("mini-lookup", "迷你查词"), ("capture-ask", "框选提问") })
            root.Children.Add(Ui.SettingRow("", label, "全局有效，可在设置里改", Ui.HotkeyBadge(action)));
        root.Children.Add(Ui.Subtitle("小技巧"));
        root.Children.Add(Ui.Body2("· 悬浮球可以拖到任何位置，松手会吸到屏幕边；右键菜单里可以锁定位置、开关划词与悬浮查词。\n· 点悬浮球不会抢走播放器的焦点，全屏看视频时也能用。\n· 关闭主窗口只是收到托盘，从托盘图标右键「退出」才会完全关闭。\n· 截图、视频画面、PDF 都只在本机识别，只有识别出的文字会在联网翻译开启后发给你配置的翻译服务。"));
        Content = Ui.PageScroll(root, 820);
        Loaded += (_, _) => Motion.Enter(root.Children.Cast<UIElement>(), 14, 30);
    }

    private static Grid Step(string number, string title, TextBlock text, string glyph)
    {
        var badge = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = Ui.Res("AccentFillColorDefaultBrush"), Child = Ui.Text(number, 16, Microsoft.UI.Text.FontWeights.SemiBold, Ui.Res("TextOnAccentFillColorPrimaryBrush")) };
        ((TextBlock)badge.Child).HorizontalAlignment = HorizontalAlignment.Center; ((TextBlock)badge.Child).VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid { ColumnSpacing = 14 }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(badge);
        var body = Ui.Stack(4, Ui.Row(8, Ui.Icon(glyph, 18, Ui.Accent), Ui.Strong(title, 16)), text); Grid.SetColumn(body, 1); grid.Children.Add(body);
        return Ui.LiftCard(grid, 18);
    }
}

// Onboarding 首次启动的三步引导对话框，看完或跳过后不再自动出现，可从「使用帮助」重看
internal static class Onboarding
{
    public static async Task Show(XamlRoot root)
    {
        var steps = new[]
        {
            ("", "看视频时点一下悬浮球", "在任何播放器或网页看带英文字幕的视频，左键点屏幕边上的蓝色悬浮球：视频暂停，这一句字幕的译文和重点表达马上出现；再点一次继续播放。"),
            ("", "选中英文就能翻译", "在任何程序里选中英文，松手处出现「翻译」按钮；鼠标停在英文单词上会显示释义。悬浮球右键菜单可以开关。"),
            ("", "点词看懂一句话", "从首页点「开始框选」，在结果卡里点单词看释义和作用。也可以在「屏幕取词」用内置例句试一试。"),
        };
        var index = 0;
        var title = Ui.Subtitle(""); var text = Ui.Body2(""); var icon = Ui.Icon("", 40, Ui.Accent); var dots = Ui.Caption("");
        void Render() { title.Text = steps[index].Item2; text.Text = steps[index].Item3; icon.Glyph = steps[index].Item1; dots.Text = $"{index + 1} / {steps.Length}"; }
        Render();
        var install = Ui.Button("安装浏览器扩展", "\uE774", () => _ = PrepareExtension());
        install.Visibility = Core.ExtensionSync.Available && Core.BrowserBridge.DiscoveredIds.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var dialog = new ContentDialog { XamlRoot = root, Title = "欢迎使用 FloWord", Content = Ui.Stack(12, icon, title, text, dots, install), PrimaryButtonText = "下一步", CloseButtonText = "跳过", DefaultButton = ContentDialogButton.Primary, RequestedTheme = Theme.Requested };
        dialog.PrimaryButtonClick += (_, args) => { if (index < steps.Length - 1) { args.Cancel = true; index++; Render(); if (index == steps.Length - 1) dialog.PrimaryButtonText = "开始使用"; } };
        await dialog.ShowAsync();
        await App.Settings.Set("native.onboarded", true);
    }

    // PrepareExtension 将包复制到固定路径，帮助用户通过 Chrome 自带管理页完成首次加载
    internal static async Task PrepareExtension()
    {
        try
        {
            if (!Core.ExtensionSync.Available) { App.Shell?.Notice("当前构建未包含浏览器扩展。", true); return; }
            await Task.Run(Core.ExtensionSync.Prepare);
            Core.ClipboardGrab.WriteText(Core.ExtensionSync.ManagedPath);
            var chrome = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData }
                .Select(folder => Path.Combine(Environment.GetFolderPath(folder), "Google", "Chrome", "Application", "chrome.exe")).FirstOrDefault(File.Exists);
            if (chrome is not null)
            {
                var start = new System.Diagnostics.ProcessStartInfo(chrome) { UseShellExecute = true };
                start.ArgumentList.Add("chrome://extensions/");
                System.Diagnostics.Process.Start(start);
            }
            App.Shell?.Notice("路径已复制。打开 chrome://extensions，启用开发者模式 → 加载未打包的扩展程序 → 粘贴路径。", false);
        }
        catch (Exception error) { App.Shell?.Notice("准备扩展失败：" + error.Message, true); }
    }
}
