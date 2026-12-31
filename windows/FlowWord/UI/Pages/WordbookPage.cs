using System.Text.Json;
using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage.Pickers;

namespace FlowWord.UI.Pages;

// WordbookPage 单词本：左边列表，右边详情。顶部语言筛选条（默认主学语言，「全部语言」时按语言分组，同一语系相邻）、搜索与筛选；
// 可改状态、语言、标签、释义，删除可撤销，支持多选批量操作、导入导出备份
internal sealed partial class WordbookPage : AppPage
{
    private const int PageSize = 40;
    private readonly WrapPanel languageBar = new() { LineSpacing = 6 };
    private readonly List<(string Code, int Count)> languageCounts = new();
    private readonly MenuFlyoutSubItem batchLanguage = new() { Text = "语言" };
    private readonly MenuFlyoutSeparator batchLanguageSeparator = new();
    private static string language = "";   // 空表示全部语言；静态是为了换主题重建页面后保留
    private static bool languageChosen;     // 本次运行里手动选过就不再跟随主学语言
    private bool languageSupported;  // 学习引擎的单词本是否已带语言字段；没有时所有旧词条都按英语
    private bool guarding;
    private int bookTotal;
    private readonly TextBox search = new() { PlaceholderText = "搜索词句、译文、标签或来源", MinWidth = 220 };
    private readonly ComboBox kind = Combo("类型", ("", "全部类型"), ("word", "单词"), ("phrase", "短语"), ("sentence", "语句"));
    private readonly ComboBox status = Combo("学习状态", ("", "全部状态"), ("new", "新收藏"), ("learning", "学习中"), ("mastered", "已掌握"));
    private readonly ComboBox source = Combo("来源", ("", "全部来源"));
    private readonly ComboBox tag = Combo("标签", ("", "全部标签"));
    private readonly ComboBox sort = Combo("排序", ("recent", "最近加入"), ("alphabet", "按字母"), ("kind", "按类型"));
    private readonly ListView list = new() { SelectionMode = ListViewSelectionMode.Extended };
    private readonly StackPanel detail = Ui.Stack(12);
    private readonly TextBlock summary = Ui.Body2("");
    private readonly TextBlock pageInfo = Ui.Caption("");
    private readonly Button previous, next, batchDelete, batchStatus, practiceSet;
    private int loadedVersion = -1;
    private readonly Button exportAnki;
    private readonly List<JsonObject> entries = new();
    private int offset, total;
    private CancellationTokenSource? typing;
    private int queryVersion, summaryVersion;
    private bool changingFilters, saving, editing, compact, inspecting;
    private readonly WordbookDrafts drafts;
    private readonly Dictionary<string, TextBlock> draftMarkers = new();
    private int editorVersion;
    private Action updatePanes = () => { };
    private readonly StackPanel filterPanel = Ui.Stack(8);
    private readonly ScrollViewer detailScroll = new() { HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(2) };
    private readonly ToggleButton showFilters = new() { Content = "筛选" };
    private string? requestedId;
    private string? requestedText;
    internal sealed record EntryTarget(string Id, string Text, string Language);

    public WordbookPage(WordbookDrafts drafts)
    {
        this.drafts = drafts;
        NavigationCacheMode = NavigationCacheMode.Enabled;
        Ui.AutomationName(search, "搜索单词本");
        search.TextChanged += async (_, _) => { if (changingFilters) return; if (requestedId is not null && search.Text == requestedText) return; requestedId = null; queryVersion++; typing?.Cancel(); var token = (typing = new CancellationTokenSource()).Token; try { await Task.Delay(250, token); offset = 0; await Load(); } catch (TaskCanceledException) { } };
        foreach (var box in new[] { kind, status, source, tag, sort }) box.SelectionChanged += (_, _) => { if (changingFilters) return; requestedId = null; offset = 0; _ = Load(); };
        previous = Ui.Button("上一页", "", () => { offset = Math.Max(0, offset - PageSize); _ = Load(); });
        next = Ui.Button("下一页", "", () => { offset += PageSize; _ = Load(); });
        practiceSet = Ui.Button("练习本页", null, PracticeVisible);
        practiceSet.Visibility = Visibility.Collapsed;
        batchDelete = Ui.Button("删除所选", "", () => _ = DeleteSelected());
        batchStatus = Ui.Button("所选设为…", "", () => { });
        var statusMenu = new MenuFlyout();
        foreach (var (value, label) in new[] { ("new", "新收藏"), ("learning", "学习中"), ("mastered", "已掌握") }) { var item = new MenuFlyoutItem { Text = label }; item.Click += (_, _) => _ = Batch(new JsonObject { ["status"] = value }); statusMenu.Items.Add(item); }
        statusMenu.Items.Add(batchLanguageSeparator);
        statusMenu.Items.Add(batchLanguage);
        statusMenu.Opening += (_, _) => FillBatchLanguages();
        batchStatus.Flyout = statusMenu;
        exportAnki = Ui.Button("导出到 Anki / CSV", "\uE74E", () => { });
        var ankiMenu = new MenuFlyout();
        var sendAnkiItem = new MenuFlyoutItem { Text = "导出所选到 Anki" };
        sendAnkiItem.Click += (_, _) => _ = SendAnki();
        var exportCsvItem = new MenuFlyoutItem { Text = "导出所选为 CSV" };
        exportCsvItem.Click += (_, _) => _ = ExportSelectedCsv();
        var ankiSettingsItem = new MenuFlyoutItem { Text = "Anki 连接设置…" };
        ankiSettingsItem.Click += (_, _) => App.Shell?.Open("settings", "features:wordbook");
        ankiMenu.Items.Add(sendAnkiItem);
        ankiMenu.Items.Add(exportCsvItem);
        foreach (var (scope, all) in new[] { ("当前筛选结果", false), ("全部收藏", true) })
        {
            var group = new MenuFlyoutSubItem { Text = scope };
            var send = new MenuFlyoutItem { Text = "发送到 Anki" };
            var csv = new MenuFlyoutItem { Text = "另存为 CSV" };
            send.Click += async (_, _) => await ExportScope(all, true);
            csv.Click += async (_, _) => await ExportScope(all, false);
            group.Items.Add(send); group.Items.Add(csv); ankiMenu.Items.Add(group);
        }
        ankiMenu.Items.Add(new MenuFlyoutSeparator());
        ankiMenu.Items.Add(ankiSettingsItem);
        exportAnki.Flyout = ankiMenu;

        var backup = Ui.Button("备份", "\uE8B7");
        var backupMenu = new MenuFlyout();
        var export = new MenuFlyoutItem { Text = "导出备份" };
        var import = new MenuFlyoutItem { Text = "导入备份" };
        export.Click += (_, _) => _ = Export();
        import.Click += (_, _) => _ = Import();
        backupMenu.Items.Add(export); backupMenu.Items.Add(import); backup.Flyout = backupMenu;
        var review = Ui.Button("开始复习", "\uE768", () => App.Shell?.Open("review"), accent: true);
        var commands = Ui.Row(8, exportAnki, backup, review);
        var heading = Ui.Stack(4, Ui.Title("单词本"), summary);
        var header = Ui.WithAction(heading, commands);
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        header.SizeChanged += (_, e) =>
        {
            var small = e.NewSize.Width < 640;
            Grid.SetColumnSpan(heading, small ? 2 : 1);
            Grid.SetColumn(commands, small ? 0 : 1);
            Grid.SetColumnSpan(commands, small ? 2 : 1);
            Grid.SetRow(commands, small ? 1 : 0);
            header.RowSpacing = small ? 10 : 0;
        };

        Ui.AutomationName(languageBar, "语言筛选");
        search.MinWidth = 0;
        var reset = Ui.Link("清除筛选", () => { ResetFilters(); _ = Load(); });
        filterPanel.Children.Add(Ui.Wrap(8, kind, status, source, tag, reset));
        filterPanel.Visibility = Visibility.Collapsed;
        showFilters.Click += (_, _) => filterPanel.Visibility = showFilters.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        Ui.AutomationName(showFilters, "筛选单词本");
        var toolbar = Ui.Stack(10, languageBar, Ui.WithAction(search, Ui.Row(8, sort, showFilters)), filterPanel);

        list.ItemTemplate = null;
        list.IsItemClickEnabled = true;
        list.ItemClick += (_, _) =>
        {
            if (compact && !Win32.KeyDown(Win32.VK_CONTROL) && !Win32.KeyDown(Win32.VK_SHIFT))
                DispatcherQueue.TryEnqueue(() => { if (Selected is not null && list.SelectedItems.Count == 1) { inspecting = true; updatePanes(); } });
        };
        list.KeyDown += (_, args) =>
        {
            if (compact && args.Key == Windows.System.VirtualKey.Enter && Selected is not null && list.SelectedItems.Count == 1)
            {
                args.Handled = true;
                inspecting = true;
                updatePanes();
            }
        };
        list.SelectionChanged += (_, _) => { if (guarding) return; SkipHeaders(); ShowDetail(); };
        var listHost = new Grid(); listHost.RowDefinitions.Add(new RowDefinition()); listHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        listHost.Children.Add(list);
        var pager = Ui.Wrap(6, previous, pageInfo, next, practiceSet, batchStatus, batchDelete); pager.Margin = new Thickness(0, 8, 0, 0); pageInfo.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(pager, 1); listHost.Children.Add(pager);

        var split = new Grid { ColumnSpacing = 12 };
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        var listCard = Ui.Card(listHost, 8); split.Children.Add(listCard);
        detailScroll.Content = detail;
        var detailCard = Ui.Card(detailScroll, 18); Grid.SetColumn(detailCard, 1); split.Children.Add(detailCard);

        var back = Ui.Button("返回单词本", "\uE72B", () =>
        {
            inspecting = false;
            if (requestedId is not null) { ResetFilters(); _ = Load(); }
            updatePanes();
            list.Focus(FocusState.Programmatic);
        });
        var toolbarScroll = new ScrollViewer
        {
            Content = toolbar, HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        updatePanes = () =>
        {
            var opened = compact && inspecting && Selected is not null;
            var details = opened || total == 0;
            practiceSet.Visibility = entries.Count > 1 && (compact || list.SelectedItems.Count <= 1)
                ? Visibility.Visible : Visibility.Collapsed;
            header.Visibility = toolbarScroll.Visibility = opened ? Visibility.Collapsed : Visibility.Visible;
            back.Visibility = opened ? Visibility.Visible : Visibility.Collapsed;
            listCard.Visibility = compact && details ? Visibility.Collapsed : Visibility.Visible;
            detailCard.Visibility = compact && !details ? Visibility.Collapsed : Visibility.Visible;
            Grid.SetColumnSpan(listCard, compact ? 2 : 1);
            Grid.SetColumn(detailCard, compact ? 0 : 1);
            Grid.SetColumnSpan(detailCard, compact ? 2 : 1);
        };
        split.SizeChanged += (_, e) =>
        {
            compact = e.NewSize.Width < 550;
            updatePanes();
        };
        var page = new Grid { Margin = new Thickness(28, 22, 28, 22), RowSpacing = 14 };
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.SizeChanged += (_, e) => toolbarScroll.MaxHeight = Math.Max(44, e.NewSize.Height * 0.30);
        page.Children.Add(header); page.Children.Add(back);
        Grid.SetRow(toolbarScroll, 1); page.Children.Add(toolbarScroll);
        Grid.SetRow(split, 2); page.Children.Add(split);
        updatePanes();
        Content = page;
        KeyDown += WordbookKeys;
        void OnBookEvent(JsonObject value)
        {
            if (value["message"]?["type"]?.ToString() == "FLOWWORD_BOOK_CHANGED" && !saving && !editing)
                DispatcherQueue.TryEnqueue(() => _ = Refresh(keepSelection: true));
        }
        Loaded += (_, _) => App.Engine.Event += OnBookEvent;
        Unloaded += (_, _) => App.Engine.Event -= OnBookEvent;
        // 语言设置变了（范围、主学语言）就重读；只在页面显示时订阅，离开页面后回来由 Shown 重读
        Action<JsonObject> languageChanged = patch => { if (patch.ContainsKey(LearningLanguages.Key)) DispatcherQueue.TryEnqueue(() => _ = Refresh(keepSelection: true)); };
        Loaded += (_, _) => App.Settings.Changed += languageChanged;
        Unloaded += (_, _) => App.Settings.Changed -= languageChanged;
        ShowDetail();
    }

    private async Task Refresh(bool keepSelection = false) { await LoadSummary(); await Load(keepSelection); }

    // VisibleLanguages 筛选条上出现的语言：语言范围内的，加上单词本里已经有词条的，按固定顺序（同一语系相邻）
    private List<string> VisibleLanguages()
    {
        var codes = LearningLanguages.Enabled.Concat(languageCounts.Where(item => item.Count > 0).Select(item => item.Code)).Distinct();
        return codes.OrderBy(LearningLanguages.Order).ToList();
    }

    private bool MultiLanguage => VisibleLanguages().Count > 1;
    private int CountOf(string code) => languageCounts.FirstOrDefault(item => item.Code == code).Count;

    // BuildLanguageBar 「全部语言」+ 每门语言一个胶囊按钮（带条数），不同语系之间用竖线隔开，末尾是「管理语言」
    private void BuildLanguageBar()
    {
        languageBar.Children.Clear();
        var visible = VisibleLanguages();
        languageBar.Visibility = visible.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (visible.Count <= 1) return;
        languageBar.Children.Add(Pill("", "全部语言", bookTotal));
        string? group = null;
        foreach (var code in visible)
        {
            var info = LearningLanguages.Find(code);
            if (group is not null && info.Group != group) languageBar.Children.Add(new Border { Width = 1, Height = 20, Background = Ui.Res("DividerStrokeColorDefaultBrush"), Margin = new Thickness(2, 6, 10, 0), VerticalAlignment = VerticalAlignment.Top });
            group = info.Group;
            languageBar.Children.Add(Pill(code, info.Name, CountOf(code)));
        }
        var manage = Ui.Link("管理语言…", () => App.Shell?.Open("settings", "language"));
        manage.Margin = new Thickness(0, 4, 0, 0);
        languageBar.Children.Add(manage);
    }

    private ToggleButton Pill(string code, string label, int count)
    {
        var pill = new ToggleButton
        {
            Content = Ui.Row(6, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = count.ToString(), FontSize = 12, Opacity = 0.72, VerticalAlignment = VerticalAlignment.Center }),
            IsChecked = code == language,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(14, 5, 14, 6),
            Margin = new Thickness(0, 0, 8, 0),
        };
        Ui.AutomationName(pill, code.Length == 0 ? "全部语言" : "只看" + label);
        pill.Click += (_, _) => { languageChosen = true; SelectLanguage(code); };
        return pill;
    }

    private void SelectLanguage(string code)
    {
        if (code == language) { BuildLanguageBar(); return; }
        requestedId = null;
        language = code; offset = 0;
        BuildLanguageBar();
        _ = Load();
    }

    // FillBatchLanguages 「所选设为…」菜单里的语言子菜单，只在用到多门语言时出现
    private void FillBatchLanguages()
    {
        batchLanguage.Items.Clear();
        var multi = MultiLanguage;
        batchLanguage.Visibility = batchLanguageSeparator.Visibility = multi ? Visibility.Visible : Visibility.Collapsed;
        if (!multi) return;
        foreach (var code in VisibleLanguages())
        {
            var item = new MenuFlyoutItem { Text = LearningLanguages.Find(code).Name };
            item.Click += (_, _) => _ = Batch(new JsonObject { ["language"] = code });
            batchLanguage.Items.Add(item);
        }
    }

    // SkipHeaders 分组标题不可选：点到、键盘移到或全选时都把它去掉；只剩标题时改选它下面的第一条
    private void SkipHeaders()
    {
        if (guarding) return;
        var headers = list.SelectedItems.OfType<ListViewItem>().Where(item => item.Tag is null).ToList();
        if (headers.Count == 0) return;
        guarding = true;
        try
        {
            foreach (var header in headers) list.SelectedItems.Remove(header);
            if (list.SelectedItems.Count == 0)
            {
                var index = list.Items.IndexOf(headers[^1]);
                if (list.Items.Skip(index + 1).OfType<ListViewItem>().FirstOrDefault(item => item.Tag is not null) is { } next) list.SelectedItem = next;
            }
        }
        finally { guarding = false; }
    }

    // GroupHeader 「全部语言」时每门语言前的分组标题：中文名、本名和这门语言的条数
    private ListViewItem GroupHeader(string code, bool first)
    {
        var info = LearningLanguages.Find(code);
        var grid = new Grid { ColumnSpacing = 8, Padding = new Thickness(4, first ? 2 : 14, 4, 4), BorderBrush = Ui.Res("DividerStrokeColorDefaultBrush"), BorderThickness = new Thickness(0, 0, 0, 1) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var name = Ui.Text(info.Name, 14, FontWeights.SemiBold, Ui.Accent, wrap: false);
        var native = Ui.Caption(info.Native); native.VerticalAlignment = VerticalAlignment.Center;
        var count = Ui.Caption($"{CountOf(code)} 条"); count.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(name);
        Grid.SetColumn(native, 1); grid.Children.Add(native);
        Grid.SetColumn(count, 2); grid.Children.Add(count);
        var item = new ListViewItem { Content = grid, Tag = null, IsHitTestVisible = false, IsTabStop = false, MinHeight = 0, Padding = new Thickness(12, 0, 12, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        Ui.AutomationName(item, $"{info.Name}分组");
        return item;
    }

    private static ComboBox Combo(string name, params (string Value, string Label)[] options)
    {
        var box = new ComboBox { MinWidth = 120 };
        foreach (var (value, label) in options) box.Items.Add(new ComboBoxItem { Content = label, Tag = value });
        box.SelectedIndex = 0; Ui.AutomationName(box, name + "筛选");
        return box;
    }

    private static string Value(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";

    public override void Shown(object? parameter)
    {
        inspecting = parameter is EntryTarget;
        if (parameter is EntryTarget target)
        {
            ResetFilters(target.Text);
            requestedId = target.Id;
            requestedText = target.Text;
            language = target.Language; languageChosen = true;
        }
        if (parameter is string code && (code.Length == 0 || LearningLanguages.Known(code))) { requestedId = null; language = code; languageChosen = true; offset = 0; }
        _ = Refresh();
    }

    private void ResetFilters(string text = "")
    {
        typing?.Cancel();
        queryVersion++;
        changingFilters = true;
        search.Text = text;
        foreach (var box in new[] { kind, status, source, tag, sort }) box.SelectedIndex = 0;
        changingFilters = false;
        offset = 0; requestedId = null;
        language = ""; languageChosen = true;
        BuildLanguageBar();
    }

    // LoadSummary 读取总数、各语言条数、来源与标签，用于头部统计、语言筛选条和筛选下拉；
    // 没手动选过语言时默认筛主学语言（只用到一门语言时不筛）
    private async Task LoadSummary()
    {
        var version = ++summaryVersion;
        var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_SUMMARY" });
        if (version != summaryVersion || result["ok"]?.GetValue<bool>() != true) return;
        var counts = result["counts"] as JsonObject;
        bookTotal = result["total"]?.GetValue<int>() ?? 0;
        summary.Text = $"共 {bookTotal} 条 · 单词 {counts?["word"] ?? 0} · 短语 {counts?["phrase"] ?? 0} · 语句 {counts?["sentence"] ?? 0}";
        languageCounts.Clear();
        languageSupported = result["languages"] is JsonArray;
        if (result["languages"] is JsonArray languages)
            foreach (var item in languages.OfType<JsonObject>())
                if (item["code"]?.ToString() is { } code && LearningLanguages.Known(code)) languageCounts.Add((code, item["count"]?.GetValue<int>() ?? 0));
        if (!languageSupported && bookTotal > 0) languageCounts.Add(("en", bookTotal));
        var visible = VisibleLanguages();
        if (visible.Count <= 1) language = "";
        else if (!languageChosen) language = visible.Contains(LearningLanguages.Primary) ? LearningLanguages.Primary : "";
        else if (language.Length > 0 && !visible.Contains(language)) language = "";
        BuildLanguageBar();
        changingFilters = true;
        Refill(source, (result["sources"] as JsonArray)?.OfType<JsonObject>().Select(item => (item["id"]?.ToString() ?? "", $"{item["title"]} ({item["count"]})")) ?? []);
        Refill(tag, (result["tags"] as JsonArray)?.Select(item => (item?.ToString() ?? "", item?.ToString() ?? "")) ?? []);
        changingFilters = false;
    }

    private static void Refill(ComboBox box, IEnumerable<(string Value, string Label)> options)
    {
        var selected = Value(box);
        while (box.Items.Count > 1) box.Items.RemoveAt(1);
        foreach (var (value, label) in options) box.Items.Add(new ComboBoxItem { Content = label.Length > 40 ? label[..40] + "…" : label, Tag = value });
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag?.ToString() == selected) ?? box.Items[0];
    }

    // Load 按当前筛选读取一页条目；「全部语言」且用到多门语言时按语言分组（引擎按语言顺序排，本页再稳定排一次），每组前加标题
    private async Task Load(bool keepSelection = false)
    {
        var version = ++queryVersion;
        var selectedId = requestedId ?? (keepSelection ? (list.SelectedItem as ListViewItem)?.Tag?.ToString() : null);
        var filterCount = new[] { kind, status, source, tag }.Count(box => Value(box).Length > 0);
        showFilters.Content = filterCount == 0 ? "筛选" : $"筛选 · {filterCount}";
        var grouped = language.Length == 0 && MultiLanguage;
        var query = CurrentQuery(offset, PageSize);
        JsonObject result;
        if (requestedId is { } id)
        {
            var found = await App.Engine.Send(new JsonObject { ["type"] = "DESKTOP_BOOK_ENTRY", ["id"] = id });
            if (version != queryVersion) return;
            var item = found["entry"];
            result = new JsonObject
            {
                ["ok"] = found["ok"]?.DeepClone(), ["error"] = found["error"]?.DeepClone(),
                ["entries"] = item is null ? new JsonArray() : new JsonArray(item.DeepClone()), ["total"] = item is null ? 0 : 1,
            };
        }
        else if (!languageSupported && language.Length > 0 && language != "en") result = new JsonObject { ["ok"] = true, ["total"] = 0, ["entries"] = new JsonArray() };   // 引擎还没有语言字段时旧词条都是英语
        else result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_QUERY", ["query"] = query });
        if (version != queryVersion) return;
        if (result["ok"]?.GetValue<bool>() != true) { App.Shell?.Notice(result["error"]?.ToString() ?? "读取单词本失败", true); return; }
        total = result["total"]?.GetValue<int>() ?? 0;
        if (offset > 0 && offset >= total)
        {
            offset = Math.Max(0, (total - 1) / PageSize * PageSize);
            await Load(keepSelection);
            return;
        }
        loadedVersion = version;
        entries.Clear(); entries.AddRange((result["entries"] as JsonArray)?.OfType<JsonObject>() ?? []);
        if (grouped)
        {
            var ordered = entries.OrderBy(entry => LearningLanguages.Order(LearningLanguages.EntryLanguage(entry))).ToList();
            entries.Clear(); entries.AddRange(ordered);
        }
        list.Items.Clear();
        draftMarkers.Clear();
        string? current = null;
        foreach (var entry in entries)
        {
            var code = LearningLanguages.EntryLanguage(entry);
            if (grouped && code != current) { list.Items.Add(GroupHeader(code, current is null)); current = code; }
            list.Items.Add(Row(entry));
        }
        pageInfo.Text = total == 0 ? "没有符合条件的条目" : $"{offset + 1}–{Math.Min(total, offset + PageSize)} / {total}";
        previous.IsEnabled = offset > 0; next.IsEnabled = offset + PageSize < total;
        if (selectedId is not null) list.SelectedItem = list.Items.OfType<ListViewItem>().FirstOrDefault(item => item.Tag?.ToString() == selectedId);
        if (requestedId is not null && list.SelectedItem is null)
        {
            requestedId = null;
            inspecting = false;
            ShowDetail();
            App.Shell?.Notice("没有在当前结果中找到该词条，请重新搜索。", true);
            return;
        }
        if (list.SelectedItem is null && list.Items.OfType<ListViewItem>().FirstOrDefault(item => item.Tag is not null) is { } first) list.SelectedItem = first;
        if (list.SelectedItem is not null) list.ScrollIntoView(list.SelectedItem);
        else ShowDetail();
    }

    // 只练屏幕上这页或明确多选的条目。按当前排序取 ID，跳过语言分组标题。
    private void PracticeVisible()
    {
        if (editing) { App.Shell?.Notice("请先保存词条修改。", true); return; }
        if (loadedVersion != queryVersion) { App.Shell?.Notice("筛选结果正在更新，请稍后再试。", false); return; }
        var chosen = list.SelectedItems.OfType<ListViewItem>().Select(row => row.Tag as string)
            .OfType<string>().ToHashSet(StringComparer.Ordinal);
        var ids = entries.Select(row => row["id"]?.ToString()).OfType<string>()
            .Where(id => chosen.Count < 2 || chosen.Contains(id)).ToArray();
        if (ids.Length == 0 || HasUnfinished(ids)) return;
        App.Shell?.Open("review", new ReviewPage.PracticeTarget(Ids: ids));
    }

    private bool HasUnfinished(IEnumerable<string> ids)
    {
        if (!ids.Any(drafts.Contains)) return false;
        App.Shell?.Notice("所选词条有未保存的修改，请先保存或放弃草稿。", true);
        return true;
    }

    private ListViewItem Row(JsonObject entry)
    {
        var kindLabel = entry["kind"]?.ToString() switch { "word" => "单词", "phrase" => "短语", _ => "语句" };
        var state = entry["status"]?.ToString() switch { "learning" => "学习中", "mastered" => "已掌握", _ => "新收藏" };
        var text = Ui.Text(RecentLearning.Preview(entry["text"]?.ToString() ?? ""), 15, FontWeights.SemiBold, wrap: false);
        var meaning = Ui.Text(RecentLearning.Preview(entry["translation"]?.ToString() ?? ""), 13, null, Ui.Secondary, wrap: false);
        var meta = Ui.Caption($"{kindLabel} · {state}"); meta.HorizontalAlignment = HorizontalAlignment.Right;
        var grid = new Grid { ColumnSpacing = 12, Padding = new Thickness(4, 6, 4, 6) }; grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var marker = Ui.Text("未保存", 12, FontWeights.SemiBold, Ui.Accent);
        var id = entry["id"]!.ToString();
        draftMarkers[id] = marker;
        marker.Visibility = drafts.Contains(id) ? Visibility.Visible : Visibility.Collapsed;
        var side = Ui.Stack(1, meta, marker);
        grid.Children.Add(Ui.Stack(2, text, meaning)); Grid.SetColumn(side, 1); side.VerticalAlignment = VerticalAlignment.Center; grid.Children.Add(side);
        var item = new ListViewItem { Content = grid, Tag = entry["id"]?.ToString(), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        Ui.AutomationName(item, entry["text"]?.ToString() ?? "");
        return item;
    }

    private JsonObject? Selected => list.SelectedItem is ListViewItem item ? entries.FirstOrDefault(entry => entry["id"]?.ToString() == item.Tag?.ToString()) : null;

    // ShowDetail 在右侧显示选中条目：可朗读、改释义、标签和状态，查看全部来源语境并回到原文
    private void ShowDetail()
    {
        var editor = ++editorVersion;
        editing = false;
        updatePanes();
        detailScroll.ChangeView(null, 0, null, true);
        detail.Children.Clear();
        exportAnki.IsEnabled = !exportingScope;
        var many = list.SelectedItems.Count > 1;
        var label = many ? "练习所选" : "练习本页";
        practiceSet.Content = $"{label} · {(many ? list.SelectedItems.Count : entries.Count)}";
        Ui.AutomationName(practiceSet, label);
        ToolTipService.SetToolTip(practiceSet, many ? "按列表顺序练习所选收藏，不改变复习计划" : "按当前筛选与排序练这一页。按住 Ctrl 或 Shift 可多选");
        batchDelete.Visibility = batchStatus.Visibility = many ? Visibility.Visible : Visibility.Collapsed;
        if (many)
        {
            var ids = list.SelectedItems.OfType<ListViewItem>().Select(item => item.Tag as string).OfType<string>().ToHashSet();
            var selected = entries.Where(row => ids.Contains(row["id"]!.ToString())).ToList();
            var start = Ui.Button("练习所选", "\uE768", PracticeVisible, accent: true);
            detail.Children.Add(Ui.WithAction(Ui.Subtitle($"已选 {selected.Count} 条"), start));
            detail.Children.Add(Ui.Body2("按列表顺序练习，不改变复习计划。按住 Ctrl 或 Shift 可继续多选。"));
            foreach (var row in selected)
            {
                var word = Ui.Strong(row["text"]!.ToString(), 16);
                word.TextWrapping = TextWrapping.Wrap;
                var example = (row["contexts"] as JsonArray)?.LastOrDefault()?["sentence"]?.ToString();
                var hint = string.IsNullOrWhiteSpace(example) ? row["translation"]?.ToString() : example;
                var content = Ui.Stack(5, word);
                if (!string.IsNullOrWhiteSpace(hint))
                {
                    var preview = Ui.Body2(hint);
                    preview.MaxLines = 2; preview.TextTrimming = TextTrimming.CharacterEllipsis;
                    content.Children.Add(preview);
                }
                detail.Children.Add(Ui.Card(content, 12));
            }
            return;
        }
        if (Selected is not { } entry)
        {
            if (total == 0 && bookTotal > 0 && language.Length > 0 && CountOf(language) == 0 && search.Text.Length == 0)
            {
                var name = LearningLanguages.Find(language).Name;
                detail.Children.Add(Ui.Subtitle($"还没有{name}词条"));
                detail.Children.Add(Ui.Body2($"在{name}网页、视频或任何程序里划词、框选后点「加入」，就会收进这里。语言认错的词条可以在详情里改。"));
                detail.Children.Add(Ui.Link("查看全部语言 →", () => { languageChosen = true; SelectLanguage(""); }));
                return;
            }
            if (total == 0 && bookTotal > 0)
            {
                detail.Children.Add(Ui.Subtitle("没有匹配的词条"));
                detail.Children.Add(Ui.Body2("换个关键词，或清除筛选后查看全部收藏。"));
                detail.Children.Add(Ui.Button("清除搜索和筛选", null, () => { ResetFilters(); _ = Load(); }));
                return;
            }
            detail.Children.Add(Ui.Subtitle(total == 0 ? "单词本还是空的" : "选择一条查看详情"));
            detail.Children.Add(Ui.Body2(total == 0 ? "在查词页、框选结果卡、学习浏览器的视频或划词卡里点「加入」，收藏的词句会出现在这里，并按记忆曲线安排复习。" : "点击条目查看释义、来源语境，也可以编辑或删除。"));
            if (total == 0) detail.Children.Add(Ui.Button("去查词", "\uE721", () => App.Shell?.Open("lookup"), accent: true));
            return;
        }
        var text = entry["text"]?.ToString() ?? "";
        var entryLanguage = LearningLanguages.EntryLanguage(entry);
        var id = entry["id"]!.ToString();
        var version = (long?)entry["updatedAt"] ?? 0;
        var original = new WordbookDrafts.Fields((entry["translation"]?.ToString() ?? "").ReplaceLineEndings("\n"), entry["partOfSpeech"]?.ToString() ?? "",
            string.Join("，", (entry["tags"] as JsonArray)?.Select(item => item?.ToString()) ?? []),
            entry["status"]?.ToString() ?? "new", entryLanguage);
        var draft = drafts.Find(id);
        var values = draft?.Values ?? original;
        var practice = Ui.Button("练习", "\uE768", () =>
        {
            if (editing) { App.Shell?.Notice("请先保存词条修改。", true); return; }
            App.Shell?.Open("review", new ReviewPage.PracticeTarget(entry["id"]!.ToString()));
        }, tooltip: "自由练习这条收藏，不改变复习进度");
        var edit = Ui.Button("编辑", "\uE70F");
        var heading = Ui.Text(text, text.Length > 40 ? 20 : 26, FontWeights.SemiBold);
        heading.IsTextSelectionEnabled = true;
        var tools = Ui.Row(4, LearningViews.SpeakButton(text, entryLanguage), practice, edit);
        var titleRow = Ui.WithAction(heading, tools);
        titleRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        titleRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        titleRow.SizeChanged += (_, args) =>
        {
            var stacked = args.NewSize.Width < 380 || text.Length > 26;
            Grid.SetColumnSpan(heading, stacked ? 2 : 1);
            Grid.SetColumn(tools, stacked ? 0 : 1);
            Grid.SetColumnSpan(tools, stacked ? 2 : 1);
            Grid.SetRow(tools, stacked ? 1 : 0);
            titleRow.RowSpacing = stacked ? 6 : 0;
        };
        detail.Children.Add(titleRow);
        var meaning = new TextBox { Text = values.Meaning, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Header = "释义", MinHeight = 64 };
        var part = new TextBox { Text = values.Part, Header = "词性 / 分类", MinWidth = 140 };
        var tags = new TextBox { Text = values.Tags, Header = "标签（用逗号分隔）" };
        var state = Combo("学习状态", ("new", "新收藏"), ("learning", "学习中"), ("mastered", "已掌握")); state.Header = "学习状态";
        state.SelectedItem = state.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag?.ToString() == values.Status) ?? state.Items[0];
        // 语言：只在用到多门语言（或这条不是英语）时出现，用来改正认错的语言
        var languageBox = Combo("词条语言", VisibleLanguages().Append(entryLanguage).Append(values.Language).Distinct().OrderBy(LearningLanguages.Order).Select(code => (code, LearningLanguages.Find(code).Name)).ToArray()); languageBox.Header = "语言";
        languageBox.SelectedItem = languageBox.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag?.ToString() == values.Language) ?? languageBox.Items[0];
        var editable = new WrapPanel { LineSpacing = 8 };
        foreach (var element in MultiLanguage || entryLanguage != "en" || values.Language != entryLanguage ? new FrameworkElement[] { state, languageBox, part } : new FrameworkElement[] { state, part }) { element.Margin = new Thickness(0, 0, 8, 0); editable.Children.Add(element); }
        var changeHint = Ui.Caption("");
        var discard = Ui.Link("放弃修改", () =>
        {
            if (editor == editorVersion && drafts.Find(id) is { } current) DiscardDraft(id, current);
        });
        var draftBar = Ui.WithAction(changeHint, discard);
        var save = Ui.Button("保存修改", "\uE74E", () =>
        {
            if (editor == editorVersion && drafts.Find(id) is { } current) _ = SaveEdits(entry, current);
        }, accent: true);
        void TrackEdits()
        {
            if (editor != editorVersion) return;
            drafts.Track(id, version, original, new(meaning.Text.ReplaceLineEndings("\n"), part.Text, tags.Text, Value(state), Value(languageBox)));
            var pending = drafts.Find(id);
            editing = pending is not null;
            save.IsEnabled = editing;
            draftBar.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            if (draftMarkers.TryGetValue(id, out var marker)) marker.Visibility = draftBar.Visibility;
            changeHint.Text = pending is not null && pending.Version != version
                ? "词条已在别处更新，草稿已保留。请核对后再编辑。"
                : "未保存 · 切换词条会保留，退出应用后清空";
        }
        foreach (var field in new[] { meaning, part, tags }) field.TextChanging += (_, _) => TrackEdits();
        state.SelectionChanged += (_, _) => TrackEdits();
        languageBox.SelectionChanged += (_, _) => TrackEdits();
        TrackEdits();
        var extra = new Expander
        {
            Header = "学习状态、词性和标签", Content = Ui.Stack(10, editable, tags),
            IsExpanded = (values with { Meaning = original.Meaning }) != original,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        var editorPanel = Ui.Stack(10, meaning, extra, draftBar, Ui.Wrap(6, save));
        StackPanel readPanel = null!;
        readPanel = ReadingFields(entry, original, () => ChangeEditor(true));
        void FocusMeaning()
        {
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (editor == editorVersion && IsLoaded && meaning.IsLoaded &&
                    editorPanel.Visibility == Visibility.Visible && !MainWindow.NoActivateTest)
                    meaning.Focus(FocusState.Programmatic);
            });
        }
        void OnMeaningLoaded(object sender, RoutedEventArgs args)
        {
            meaning.Loaded -= OnMeaningLoaded;
            FocusMeaning();
        }
        void ChangeEditor(bool open, bool focus = true)
        {
            if (editor != editorVersion) return;
            editorPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            readPanel.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            edit.Content = Ui.Row(5, Ui.Icon(open ? "\uE8A5" : "\uE70F", 14), Ui.Text(open ? "阅读" : "编辑"));
            Ui.AutomationName(edit, open ? "返回阅读" : "编辑词条");
            meaning.Loaded -= OnMeaningLoaded;
            if (!open || !focus) return;
            if (meaning.IsLoaded) FocusMeaning();
            else meaning.Loaded += OnMeaningLoaded;
        }
        edit.Click += (_, _) =>
        {
            ChangeEditor(editorPanel.Visibility != Visibility.Visible);
            if (editing && editorPanel.Visibility != Visibility.Visible)
                App.Shell?.Notice("阅读时显示已保存的内容，点编辑可继续修改草稿。", false);
        };
        detail.Children.Add(readPanel);
        detail.Children.Add(editorPanel);
        ChangeEditor(draft is not null, focus: false);
        var review = entry["review"] as JsonObject;
        if (review is not null) detail.Children.Add(Ui.Caption($"下次复习：{DateTimeOffset.FromUnixTimeMilliseconds(review["dueAt"]?.GetValue<long>() ?? 0).LocalDateTime:M月d日} · 已复习 {review["repetitions"]} 次"));
        FrameworkElement contextTitle = Ui.Strong("来源语境");
        if (entry["kind"]?.ToString() != "sentence")
            contextTitle = Ui.WithAction(contextTitle, Ui.Link("补充例句", async () =>
            {
                if (editing) { App.Shell?.Notice("请先保存上方的词条修改。", true); return; }
                await ExampleEditor.Add(XamlRoot, entry);
            }));
        var contexts = Ui.Stack(8, contextTitle, Ui.Caption("读取中…"));
        detail.Children.Add(contexts);
        var delete = Ui.Button("删除", "\uE74D", () => _ = Delete(entry));
        delete.Background = Ui.Subtle;
        detail.Children.Add(delete);
        _ = LoadOccurrences(entry, contexts);
    }

    private async Task LoadOccurrences(JsonObject entry, StackPanel host)
    {
        var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_OCCURRENCES", ["id"] = entry["id"]?.DeepClone() });
        if (host.Children.Count > 1) host.Children.RemoveAt(1);
        var occurrences = (result["occurrences"] as JsonArray)?.OfType<JsonObject>().ToList() ?? new();
        if (result["ok"]?.GetValue<bool>() != true) { host.Children.Add(Ui.Body2(result["error"]?.ToString() ?? "暂时无法读取语境")); return; }
        if (occurrences.Count == 0) { host.Children.Add(Ui.Body2("还没有原句。划词收藏时会一起保留所在句。")); return; }
        foreach (var occurrence in occurrences)
        {
            var capture = occurrence["capture"] as JsonObject; var sentence = capture?["sentence"]?.ToString() ?? ""; var title = capture?["title"]?.ToString() ?? capture?["url"]?.ToString() ?? "";
            if (capture?["source"]?["kind"]?.ToString() == "desktop") title = $"桌面 · {capture["source"]?["desktop"]?["process"]}" + (title.Length > 0 ? " · " + title : "");
            var time = capture?["time"]?.GetValue<double?>() is { } seconds ? $" · {TimeSpan.FromSeconds(seconds):m\\:ss}" : "";
            var local = string.Equals(capture?["source"]?["desktop"]?["process"]?.ToString(), "FloWord", StringComparison.OrdinalIgnoreCase);
            var back = Ui.Link(local ? "查看原句" : "回到原文", async () =>
            {
                if (local) App.Shell?.Open("lookup", new LookupPage.LocalSentence(sentence));
                else if (capture is not null) await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_REPLAY_SOURCE", ["source"] = capture.DeepClone() });
            });
            var language = LearningLanguages.EntryLanguage(entry);
            var example = ExampleLine(sentence, entry["text"]?.ToString() ?? "", (int?)capture?["wordStart"], language);
            var sourceBody = Ui.Stack(7, Ui.WithAction(example, LearningViews.SpeakButton(sentence, language)));
            var sentenceMeaning = capture?["translation"]?.ToString() ?? "";
            var contextual = occurrence["translation"]?.ToString() ?? "";
            if (sentenceMeaning.Length > 0 && sentenceMeaning != entry["translation"]?.ToString()) sourceBody.Children.Add(Ui.Body2(sentenceMeaning));
            if (entry["kind"]?.ToString() != "sentence")
            {
                var edit = Ui.Link("改本句词义", async () =>
                {
                    if (editing) { App.Shell?.Notice("请先保存上方的词条修改。", true); return; }
                    await ExampleEditor.EditMeaning(XamlRoot, occurrence["id"]!.ToString(), sentence, contextual);
                });
                sourceBody.Children.Add(Ui.WithAction(Ui.Text(contextual.Length > 0 ? $"本句词义  {contextual}" : "本句暂无单独释义", 13, FontWeights.SemiBold, Ui.Accent), edit, 6));
            }
            sourceBody.Children.Add(Ui.WithAction(Ui.Caption(title + time), back, 6));
            host.Children.Add(Ui.Card(sourceBody, 14));
        }
    }

    private void DiscardDraft(string id, WordbookDrafts.Draft expected)
    {
        if (saving || !drafts.Discard(id, expected)) return;
        if (draftMarkers.TryGetValue(id, out var marker)) marker.Visibility = Visibility.Collapsed;
        if (Selected?["id"]?.ToString() == id)
        {
            ShowDetail();
            _ = Refresh(keepSelection: true);
        }
    }

    private async Task SaveEdits(JsonObject entry, WordbookDrafts.Draft draft)
    {
        var (meaning, part, tagText, state, entryLanguage) = draft.Values;
        var id = entry["id"]!.ToString();
        var tags = new JsonArray(tagText.Split(new[] { ',', '，', '、' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().Select(item => (JsonNode)JsonValue.Create(item)!).ToArray());
        if (saving) return;
        // 一次提交所有字段。updatedAt 是打开编辑器时的版本号，由引擎在同一事务内检查并递增。
        var updated = (JsonObject)entry.DeepClone();
        updated["updatedAt"] = draft.Version;
        updated["translation"] = meaning.Trim();
        updated["partOfSpeech"] = part.Trim().Length > 0 ? part.Trim() : "未分类";
        updated["tags"] = tags;
        updated["status"] = state;
        if (LearningLanguages.Known(entryLanguage)) updated["language"] = entryLanguage;
        saving = true;
        try
        {
            var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_SAVE", ["entry"] = updated, ["replaceId"] = entry["id"]!.DeepClone(), ["preserveCaptures"] = true });
            if (result["ok"]?.GetValue<bool>() != true)
            {
                App.Shell?.Notice(result["error"]?.ToString() ?? "保存失败，输入已保留", true, "放弃修改并刷新", () => DiscardDraft(id, draft));
                return;
            }
            if (result["entry"] is not JsonObject saved || (long?)saved["updatedAt"] is not { } savedVersion)
            {
                App.Shell?.Notice("无法确认保存版本，草稿已保留。", true);
                return;
            }
            drafts.Saved(id, draft, savedVersion);
            if (requestedId == id)
            {
                requestedId = saved["id"]?.ToString();
                language = LearningLanguages.EntryLanguage(saved);
            }
            await Refresh(keepSelection: true);
            App.Shell?.Notice("已保存", false);
        }
        finally { saving = false; }
    }

    private async Task Delete(JsonObject entry)
    {
        if (HasUnfinished(new[] { entry["id"]!.ToString() })) return;
        if (requestedId == entry["id"]?.ToString()) ResetFilters();
        var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_DELETE", ["id"] = entry["id"]!.DeepClone() });
        Undo(result, 1);
    }

    private async Task DeleteSelected()
    {
        var ids = new JsonArray(list.SelectedItems.OfType<ListViewItem>().Select(item => (JsonNode)JsonValue.Create(item.Tag?.ToString() ?? "")!).ToArray());
        if (HasUnfinished(ids.Select(value => value!.ToString()))) return;
        var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_DELETE_MANY", ["ids"] = ids });
        Undo(result, ids.Count);
    }

    // Undo 删除后在顶部给出撤销入口
    private void Undo(JsonObject result, int count)
    {
        if (result["ok"]?.GetValue<bool>() != true) { App.Shell?.Notice(result["error"]?.ToString() ?? "删除失败", true); return; }
        if (result["undoToken"]?.ToString() is { Length: > 0 } token)
            App.Shell?.Deletions.Offer(token, result["deleted"]?.GetValue<int>() ?? count);
        else App.Shell?.Notice("已删除，暂时无法取得撤销凭据。", true);
    }

    private async Task Batch(JsonObject patch)
    {
        var ids = new JsonArray(list.SelectedItems.OfType<ListViewItem>().Select(item => (JsonNode)JsonValue.Create(item.Tag?.ToString() ?? "")!).ToArray());
        if (HasUnfinished(ids.Select(value => value!.ToString()))) return;
        var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_BATCH", ["ids"] = ids, ["patch"] = patch });
        App.Shell?.Notice(result["ok"]?.GetValue<bool>() == true ? $"已更新 {ids.Count} 条" : result["error"]?.ToString() ?? "批量修改失败", result["ok"]?.GetValue<bool>() != true);
    }

    private async Task Export()
    {
        var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_EXPORT", ["query"] = new JsonObject() });
        if (result["ok"]?.GetValue<bool>() != true) { App.Shell?.Notice(result["error"]?.ToString() ?? "导出失败", true); return; }
        var picker = new FileSavePicker { SuggestedFileName = $"FlowWord-单词本-{DateTime.Now:yyyyMMdd}" }; picker.FileTypeChoices.Add("JSON 备份", [".json"]);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, App.ShellHandle);
        var file = await picker.PickSaveFileAsync(); if (file is null) return;
        await Windows.Storage.FileIO.WriteTextAsync(file, result["backup"]!.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        if (BookBackup.Mode == "remind") await BookBackup.ManualSaved();
        App.Shell?.Notice("已导出到 " + file.Path + "（不含模型密钥）", false);
    }

    private async Task SendAnki()
    {
        var ids = list.SelectedItems.OfType<ListViewItem>().Select(item => item.Tag?.ToString()).ToHashSet();
        var selected = entries.Where(entry => ids.Contains(entry["id"]?.ToString())).ToArray();
        if (selected.Length == 0) { App.Shell?.Notice("请先在左侧选择要导出的词条", true); return; }
        await SendAnki(selected);
    }

    private async Task SendAnki(JsonObject[] selected)
    {
        exportAnki.IsEnabled = false;
        try
        {
            var result = await AnkiExport.Export(selected);
            var added = result["added"]?.GetValue<int>() ?? 0;
            var updated = result["updated"]?.GetValue<int>() ?? 0;
            var failed = result["failed"] as JsonArray;
            if (result["ok"]?.GetValue<bool>() == true && failed?.Count is null or 0)
            {
                App.Shell?.Notice($"Anki 已新增 {added} 张、更新 {updated} 张。", false); return;
            }
            var error = result["error"]?.ToString() ?? (failed is { Count: > 0 } ? failed[0]?["error"]?.ToString() : null) ?? "Anki 导出失败";
            var dialog = new ContentDialog { Title = "导出到 Anki", Content = Ui.Body2($"已新增 {added} 张、更新 {updated} 张。{error}"), PrimaryButtonText = "改为导出 CSV", CloseButtonText = "关闭", XamlRoot = XamlRoot };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary) await ExportCsv(selected);
        }
        catch (Exception error) { App.Shell?.Notice(error.Message, true); }
        finally { exportAnki.IsEnabled = true; }
    }

    private async Task ExportSelectedCsv()
    {
        var ids = list.SelectedItems.OfType<ListViewItem>().Select(item => item.Tag?.ToString()).ToHashSet();
        var selected = entries.Where(entry => ids.Contains(entry["id"]?.ToString())).ToArray();
        if (selected.Length == 0) { App.Shell?.Notice("请先在左侧选择要导出的词条", true); return; }
        await ExportCsv(selected);
    }

    private async Task ExportCsv(JsonObject[] entries)
    {
        var csv = new System.Text.StringBuilder();
        foreach (var batch in entries.Chunk(50))
        {
            var result = await App.Engine.Send(new JsonObject { ["type"] = "DESKTOP_ANKI_CSV", ["entries"] = new JsonArray(batch.Select(entry => entry.DeepClone()).ToArray()) });
            if (result["csv"]?.ToString() is not { Length: > 0 } part) { App.Shell?.Notice(result["error"]?.ToString() ?? "CSV 导出失败", true); return; }
            if (csv.Length == 0) csv.Append(part);
            else csv.Append(part.Split(new[] { "\r\n" }, 4, StringSplitOptions.None)[3]);
        }
        var picker = new FileSavePicker { SuggestedFileName = $"FlowWord-Anki-{DateTime.Now:yyyyMMdd}" };
        picker.FileTypeChoices.Add("Anki CSV", [".csv"]);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, App.ShellHandle);
        if (await picker.PickSaveFileAsync() is not { } file) return;
        await Windows.Storage.FileIO.WriteTextAsync(file, csv.ToString());
        App.Shell?.Notice($"已导出 {entries.Length} 条 CSV。", false);
    }

    private async Task Import()
    {
        var picker = new FileOpenPicker(); picker.FileTypeFilter.Add(".json");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, App.ShellHandle);
        var file = await picker.PickSingleFileAsync(); if (file is null) return;
        JsonNode? backup; try { backup = JsonNode.Parse(await Windows.Storage.FileIO.ReadTextAsync(file)); } catch { App.Shell?.Notice("备份文件格式无效", true); return; }
        var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_IMPORT", ["backup"] = backup });
        App.Shell?.Notice(result["ok"]?.GetValue<bool>() == true ? "导入完成" : result["error"]?.ToString() ?? "导入失败", result["ok"]?.GetValue<bool>() != true);
        await LoadSummary(); await Load();
    }
}
