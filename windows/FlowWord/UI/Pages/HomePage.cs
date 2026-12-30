using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FlowWord.UI.Pages;

// 首页按任务排列。输入、框选与剪贴板可直接操作，复习和最近学习随本机数据更新。
internal sealed partial class HomePage : AppPage
{
    private readonly LookupInput field;
    private readonly TextBlock reviewCount = Ui.Text("—", 30, FontWeights.SemiBold, Ui.Accent);
    private readonly TextBlock reviewHint = Ui.Body2("正在读取复习计划…");
    private readonly Button startReview;
    private readonly DailyGoal daily = new();
    private readonly TextBlock reviewTitle = Ui.Strong("今日复习", 16);
    private readonly ProgressBar reviewProgress = new() { Maximum = 1, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
    private readonly Border count;
    private bool freePractice;
    private readonly HyperlinkButton continuePractice;
    private readonly StackPanel status = Ui.Stack(4);
    private readonly StackPanel recent = Ui.Stack(6);
    private int refreshVersion;
    private readonly HyperlinkButton recentToggle;
    private readonly RecentLearning recentView = new(App.Settings.Flag(RecentLearning.HiddenKey));

    public HomePage()
    {
        field = new LookupInput("首页查词输入", Submit);
        var searchHeader = Ui.WithAction(Ui.Subtitle("查词与翻译"), Ui.KeyBadge("Ctrl+K"));
        var capture = Ui.Button("开始框选", "\uE7A8", () => _ = App.Capture.Start(hideMain: true), tooltip: "开始框选屏幕翻译");
        var question = AskCard.AskButton("框选提问", () => _ = App.Capture.Start(hideMain: true, ask: true), "框住文字直接提问，截图不上传");
        var clipboard = Ui.Button("翻译剪贴板", "\uE8C8", () => _ = ClipboardTools.Translate());
        var more = Ui.Button("更多", "\uE712");
        var tools = new MenuFlyout();
        void Entry(string label, string page)
        {
            var item = new MenuFlyoutItem { Text = label };
            item.Click += (_, _) => App.Shell?.Open(page);
            tools.Items.Add(item);
        }
        Entry("视频字幕", "video");
        Entry("打开 PDF", "pdf");
        Entry("学习浏览器", "browser");
        Entry("取词设置", "screen");
        var challenge = new SenseChallenge(DateTime.Today.DayOfYear % 10);
        var showChallenge = new MenuFlyoutItem { Text = "显示猜猜词义" };
        showChallenge.Click += (_, _) => challenge.Show();
        tools.Opening += (_, _) => showChallenge.Visibility = challenge.Hidden ? Visibility.Visible : Visibility.Collapsed;
        tools.Items.Add(showChallenge);
        more.Flyout = tools;
        var actions = Ui.Wrap(8, Ui.Row(6, capture, Ui.HotkeyBadge("capture")), question, clipboard, more);
        var hero = Ui.FeatureCard(StudyScene.WithArt(Ui.Stack(12, searchHeader, field.Root, actions), 157));

        startReview = Ui.Button("开始复习", "\uE768", () =>
        {
            if (App.Shell?.PendingReview is { } round && (!round.IsPractice || freePractice)) App.Shell.Open("review");
            else if (freePractice) App.Shell?.Open("review", new ReviewPage.PracticeTarget());
            else App.Shell?.OpenToday();
        }, accent: true);
        continuePractice = Ui.Link("继续练习", () => App.Shell?.Open("review"));
        continuePractice.Visibility = Visibility.Collapsed;
        var review = Ui.WithAction(Ui.Stack(2, reviewTitle, reviewHint, reviewProgress, daily.View, continuePractice), startReview);
        count = new Border { MinWidth = 54, VerticalAlignment = VerticalAlignment.Center, Child = reviewCount };
        var reviewRow = new Grid { ColumnSpacing = 10 };
        reviewRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        reviewRow.ColumnDefinitions.Add(new ColumnDefinition());
        reviewRow.Children.Add(count);
        Grid.SetColumn(review, 1);
        reviewRow.Children.Add(review);

        var hour = DateTime.Now.Hour;
        var heading = Ui.Title(hour < 6 ? "夜深了" : hour < 12 ? "早上好" : hour < 18 ? "下午好" : "晚上好");
        var top = Ui.WithAction(heading, Ui.Row(6, status, Theme.Picker()));
        recentToggle = Ui.Link("", ToggleRecent);
        UpdateRecentHeader();
        var recentHeader = Ui.WithAction(Ui.Subtitle("最近学习"), Ui.Row(8, recentToggle,
            Ui.Link("打开单词本", () => App.Shell?.Open("wordbook"))));
        var root = Ui.Stack(12, top, hero, Paths(), Ui.Card(reviewRow, 16), challenge.Element(), Ui.Stack(6, recentHeader, recent));
        Content = Ui.PageScroll(root, 900);
        Loaded += (_, _) =>
        {
            App.Engine.Event += OnChanged;
            _ = RefreshRecent();
        };
        Unloaded += (_, _) => { App.Engine.Event -= OnChanged; recentView.Collapse(); recent.Children.Clear(); };
    }

    private void Submit(string text)
    {
        App.Shell?.OpenLookup(text);
        field.SetText("");
    }

    public string Draft => this.field.Text;
    public void RestoreDraft(string value) => field.RestoreDraft(value);
    public void FocusInput() => field.FocusInput();

    public override void Shown(object? parameter)
    {
        _ = Refresh();
        DispatcherQueue.TryEnqueue(() => { if (IsLoaded) FocusInput(); });
    }

    private void OnChanged(JsonObject value)
    {
        var type = value["message"]?["type"]?.ToString();
        if (type == "FLOWWORD_DESKTOP_HISTORY_CHANGED") DispatcherQueue.TryEnqueue(() => _ = RefreshRecent());
        else if (type is "FLOWWORD_BOOK_CHANGED" or "FLOWWORD_PROVIDER_CHANGED" || value["storage"] is not null)
            DispatcherQueue.TryEnqueue(() => _ = Refresh());
    }

    private async Task Refresh()
    {
        var version = ++refreshVersion;
        var statusTask = RefreshStatus(version);
        _ = daily.Refresh();
        var summary = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_REVIEW_SUMMARY" });
        if (version != refreshVersion) return;
        var count = summary["count"]?.GetValue<int>() ?? 0;
        freePractice = summary["ok"]?.GetValue<bool>() == true && count == 0;
        var round = App.Shell?.PendingReview;
        var resume = round is not null && (!round.IsPractice || freePractice);
        var label = resume ? (round!.IsPractice ? "继续练习" : "继续复习") : freePractice ? "自由练习" : "开始复习";
        continuePractice.Visibility = round is { IsPractice: true } && !freePractice ? Visibility.Visible : Visibility.Collapsed;
        ((StackPanel)startReview.Content).Children.OfType<TextBlock>().First().Text = label;
        Ui.AutomationName(startReview, label);
        if (summary["ok"]?.GetValue<bool>() == false || summary["count"] is null)
        {
            reviewCount.Text = "—";
            reviewHint.Text = "暂时无法读取，请点右侧重试。";
            startReview.IsEnabled = true;
        }
        else
        {
            reviewCount.Text = count + (summary["capped"]?.GetValue<bool>() == true ? "+" : "");
            reviewHint.Text = count switch
            {
                0 => "今天已完成，可以随便练几句。",
                > 10 => "先复习 10 条，完成后可继续下一轮。",
                _ => $"本轮 {count} 条，按空格查看答案。",
            };
        }
        reviewTitle.Text = resume && round!.IsPractice ? (round.IsDemo ? "示例练习" : "自由练习") : "今日复习";
        this.count.Visibility = resume ? Visibility.Collapsed : Visibility.Visible;
        reviewProgress.Visibility = resume ? Visibility.Visible : Visibility.Collapsed;
        if (resume)
        {
            reviewHint.Text = round!.ProgressLabel;
            reviewProgress.Value = round.Progress;
        }
        await statusTask;
    }

    private void UpdateRecentHeader()
    {
        recent.Visibility = recentView.Hidden ? Visibility.Collapsed : Visibility.Visible;
        recentToggle.Content = recentView.Hidden ? "显示" : "隐藏";
        Ui.AutomationName(recentToggle, recentView.Hidden ? "显示最近学习" : "隐藏最近学习");
        ToolTipService.SetToolTip(recentToggle, recentView.Hidden ? "显示首页学习记录" : "只隐藏首页列表，保留学习记录");
    }

    private async void ToggleRecent()
    {
        recentView.ToggleVisibility();
        recent.Children.Clear();
        UpdateRecentHeader();
        if (!recentView.Hidden) _ = RefreshRecent();
        recentToggle.IsEnabled = false;
        try { await App.Settings.Set(RecentLearning.HiddenKey, JsonValue.Create(recentView.Hidden)); }
        catch (Exception) { App.Shell?.Notice("显示偏好未能保存，本次切换仍有效。", true); }
        finally { recentToggle.IsEnabled = true; }
    }

    // 刷新历史时只更新列表，不重绘输入框或抢走焦点
    private async Task RefreshRecent()
    {
        if (!IsLoaded || recentView.Hidden) return;
        var version = recentView.BeginRead();
        var history = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_HISTORY_LIST" });
        if (!recentView.CanDisplay(version) || !IsLoaded) return;
        recent.Children.Clear();
        if (history["ok"]?.GetValue<bool>() != true)
        {
            recent.Children.Add(Ui.WithAction(Ui.Body2("暂时无法读取最近学习"), Ui.Link("重试", () => _ = RefreshRecent())));
            return;
        }
        var contexts = (history["items"] as JsonArray)?.OfType<JsonObject>()
            .Select(item => item["context"]).OfType<JsonObject>()
            .Where(row => !string.IsNullOrWhiteSpace(row["sentence"]?.ToString())).ToArray() ?? [];
        foreach (var context in contexts.Take(recentView.DisplayCount(contexts.Length)))
        {
            var sentence = context["sentence"]!.ToString();
            var preview = RecentLearning.Preview(sentence);
            var title = RecentLearning.Preview(context["title"]?.ToString() ?? context["url"]?.ToString() ?? "", 42);
            var origin = context["source"];
            var kind = RecentLearning.Source(origin?["kind"]?.ToString(), origin?["desktop"]?["method"]?.ToString());
            var line = Ui.Text(preview, 14, wrap: false);
            line.MaxLines = 1;
            var back = Ui.Row(9, Ui.Caption(kind), Ui.Icon("\uE76C", 12, Ui.Secondary));
            var button = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(14, 9, 14, 9), CornerRadius = new CornerRadius(8),
                Content = Ui.WithAction(line, back, 14),
            };
            button.Click += async (_, _) =>
            {
                var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_CONTINUE_SOURCE", ["source"] = context.DeepClone() });
                if (result["ok"]?.GetValue<bool>() == false && IsLoaded)
                    App.Shell?.Notice("暂时无法回到来源，可以在这里重新查看原句。", true, "查看原句", () => App.Shell?.OpenLookup(sentence));
            };
            Ui.AutomationName(button, $"继续学习 {preview} · {kind}");
            ToolTipService.SetToolTip(button, title.Length > 0 ? $"回到来源 · {title}" : "回到这句话继续学习");
            recent.Children.Add(button);
        }
        if (contexts.Length > RecentLearning.PreviewCount)
        {
            recent.Children.Add(Ui.Link(recentView.Expanded ? "收起" : $"查看全部 {contexts.Length} 条", () =>
            {
                recentView.ToggleExpansion();
                _ = RefreshRecent();
            }));
        }
        if (recent.Children.Count == 0)
        {
            var hint = Ui.Stack(4, Ui.Strong("从一句英文开始"), Ui.Body2("划词、框选或暂停视频后，可以在这里回到原文。"));
            recent.Children.Add(Ui.Card(Ui.WithAction(hint, Ui.Link("1 分钟上手", () => App.Shell?.Open("help"))), 18));
        }
    }

    private async Task RefreshStatus(int version)
    {
        var online = App.Settings.Flag("flowword.onlineTranslation.v1");
        var provider = await App.Engine.Send(new JsonObject { ["type"] = "DESKTOP_PROVIDER_GET" });
        if (version != refreshVersion) return;
        status.Children.Clear();
        var config = provider["config"] as JsonObject;
        var mode = config?["mode"]?.ToString() ?? "off";
        var local = mode == "cloud" && config?["endpoint"]?.ToString() == "http://127.0.0.1:11434/v1/chat/completions";
        var ready = mode == "mymemory" || local || mode != "off" && (bool?)provider["hasKey"] == true;
        if (!ready)
        {
            var guide = Ui.Button("选择翻译方式", "\uE774", () => App.Shell?.Open("settings", "guide"));
            ToolTipService.SetToolTip(guide, "现在可以离线查词。按用途选择翻译服务。");
            status.Children.Add(guide);
            return;
        }
        var label = !online ? "离线模式" : mode switch { "cloud" => local ? "本机翻译" : "云端翻译", "codex-cli" => "本机 Codex", _ => "参考机译" };
        var settings = Ui.Button(label, !online ? "\uE753" : "\uE774", null);
        settings.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        settings.BorderThickness = new Thickness(0);
        var menu = new MenuFlyout();
        if (!online)
        {
            var enable = new MenuFlyoutItem { Text = "开启联网翻译" };
            enable.Click += async (_, _) =>
            {
                await App.Settings.Set("flowword.onlineTranslation.v1", true);
                App.Engine.Broadcast(new JsonObject { ["storage"] = new JsonObject { ["flowword.onlineTranslation.v1"] = true } }, App.Settings);
                await Refresh();
            };
            menu.Items.Add(enable);
        }
        var guideItem = new MenuFlyoutItem { Text = "按用途选择翻译方式" };
        guideItem.Click += (_, _) => App.Shell?.Open("settings", "guide");
        menu.Items.Add(guideItem);
        var configure = new MenuFlyoutItem { Text = "翻译设置" };
        configure.Click += (_, _) => App.Shell?.Open("settings", "model");
        menu.Items.Add(configure);
        settings.Flyout = menu;
        ToolTipService.SetToolTip(settings, !online ? "已启用离线词典和本机文字识别。整句翻译需要联网。" :
            config?["model"]?.ToString() ?? label);
        status.Children.Add(settings);
    }
}
