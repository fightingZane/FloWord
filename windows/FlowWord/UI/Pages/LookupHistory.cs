using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI.Pages;

internal sealed partial class LookupPage
{
    private const string HistoryKey = "native.lookupHistory";
    private const int MaxQueries = 100;
    // 外观切换会重建页面，同一应用会话共用历史。
    private static readonly List<Query> recent = new();
    private static bool historyLoaded;
    private readonly Border historyHost = new() { Visibility = Visibility.Collapsed };
    private static bool recordQueries = true, persistQueries;

    private sealed record Query(string Text, int Mode, TextDirection Direction)
    {
        public string Result = "";
        public TextDirection Pair { get; init; } = Direction.Resolve(Text);
        public string Route => TextDirection.Name(Pair.Source) + " → " + TextDirection.Name(Pair.Target);
        public bool Dictionary;
        public string View = "";
    }

    private void LoadHistory()
    {
        if (historyLoaded) return;
        historyLoaded = true;
        if (App.Settings.Get(HistoryKey) is not JsonObject state) return;
        recordQueries = state["record"]?.ToString() != "false";
        persistQueries = state["keep"]?.ToString() == "true";
        if (!persistQueries || state["items"] is not JsonArray rows) return;
        foreach (var item in rows.OfType<JsonObject>().Take(MaxQueries))
        {
            var text = item["text"]?.ToString();
            if (string.IsNullOrWhiteSpace(text) || text.Length > 2000) continue;
            if (!int.TryParse(item["mode"]?.ToString(), out var mode) || mode is < 0 or > 2) continue;
            var pair = new TextDirection(TextDirection.Checked(item["source"]?.ToString()), TextDirection.Checked(item["target"]?.ToString()));
            var resolved = new TextDirection(TextDirection.Checked(item["from"]?.ToString()), TextDirection.Checked(item["to"]?.ToString()));
            recent.Add(new Query(text, mode, pair)
            {
                Pair = resolved.Source == TextDirection.Auto || resolved.Target == TextDirection.Auto ? pair.Resolve(text) : resolved,
                Result = item["result"]?.ToString() is { Length: <= 12000 } result ? result : "",
                Dictionary = item["dictionary"]?.ToString() == "true",
                View = item["view"]?.ToString() is "term" or "sentence" or "translation" ? item["view"]!.ToString() : "",
            });
        }
    }

    // 仅保存用户手动提交的查询。默认退出即清空，用户选择保留后才把内容写到本机。
    private async void StoreHistory()
    {
        var rows = new JsonArray();
        if (persistQueries)
        {
            foreach (var item in recent)
            {
                var row = item.Direction.ToJson();
                row["text"] = item.Text;
                row["mode"] = item.Mode;
                row["from"] = item.Pair.Source;
                row["to"] = item.Pair.Target;
                row["dictionary"] = item.Dictionary;
                row["view"] = item.View;
                row["result"] = item.Result;
                rows.Add(row);
            }
        }
        try
        {
            await App.Settings.Set(HistoryKey, new JsonObject
            {
                ["record"] = recordQueries, ["keep"] = persistQueries, ["items"] = rows,
            });
        }
        catch (Exception) { App.Shell?.Notice("查词历史未能写入本机，请重试。", true); }
    }

    private void RecordResult(Query entry, string value)
    {
        translated = value;
        if (entry.Result == value) return;
        entry.Result = value;
        if (persistQueries && recent.Exists(item => ReferenceEquals(item, entry))) StoreHistory();
    }

    private void Remember(Query item)
    {
        recent.RemoveAll(previous => previous.Text == item.Text && previous.Mode == item.Mode && previous.Direction == item.Direction && previous.Pair == item.Pair);
        recent.Insert(0, item);
        if (recent.Count > MaxQueries) recent.RemoveAt(MaxQueries);
        position = 0;
        UpdateArrows();
        if (persistQueries) StoreHistory();
    }

    private void CloseHistory()
    {
        historyHost.Child = null;
        historyHost.Visibility = Visibility.Collapsed;
    }

    private void HistoryStatus()
    {
        var state = !recordQueries ? "已暂停" : persistQueries ? "本机" : "本次";
        history.Content = Ui.Row(6, Ui.Icon("\uE81C", 15), Ui.Text("查词历史"), Ui.Caption(state));
        ToolTipService.SetToolTip(history, !recordQueries ? "已暂停记录新查询" : persistQueries ? "退出后保留在本机" : "仅本次，退出后清空");
    }

    private static Button Star(Query item, string label)
    {
        var source = !item.Pair.ChineseSource;
        var text = source ? item.Text : item.Result;
        var meaning = source ? item.Result : item.Text;
        var language = source ? item.Pair.Source : item.Pair.Target;
        var star = Ui.IconButton("\uE734", "收藏历史查询 " + label, () => { }, 15);
        if (!LearningLanguages.Known(language) || string.IsNullOrWhiteSpace(text) || text.Length > 2000)
        {
            star.Visibility = Visibility.Collapsed;
            return star;
        }
        star.Click += async (_, _) =>
        {
            star.IsEnabled = false;
            var kind = item.View == "sentence" ? "sentence" : item.View == "term" ? (text.Contains(' ') ? "phrase" : "word") : LookupMode.EntryKind(text);
            if (!await Save(text, meaning, kind, language)) { star.IsEnabled = true; return; }
            star.Content = Ui.Icon("\uE735", 15, Ui.Accent);
            ToolTipService.SetToolTip(star, "已收藏");
            Ui.AutomationName(star, "已收藏 " + label);
        };
        return star;
    }

    private void ShowHistory()
    {
        if (historyHost.Child is not null) { CloseHistory(); return; }
        var search = new TextBox { PlaceholderText = "搜索原文、译文或语言", MaxLength = 200 };
        Ui.AutomationName(search, "搜索查词历史");
        var list = Ui.Stack(3);
        var view = new ScrollViewer
        {
            Content = list, HorizontalScrollMode = ScrollMode.Disabled,
            MaxHeight = Math.Clamp(history.XamlRoot.Size.Height - 385, 148, 320),
        };
        var resume = Ui.Link("回到未提交的输入", () => { CloseHistory(); BrowseTo(-1); });
        resume.Visibility = unsent is { Text.Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        var clear = Ui.Button("清空历史");
        var counting = Ui.Caption("");
        var record = new CheckBox { Content = "记录查词", IsChecked = recordQueries };
        var keep = new CheckBox { Content = "退出后保留在本机", IsChecked = persistQueries };
        var confirm = false;
        void Refresh()
        {
            confirm = false;
            clear.Content = Ui.Text("清空历史");
            Ui.AutomationName(clear, "清空历史");
            clear.IsEnabled = recent.Count > 0;
            list.Children.Clear();
            var match = search.Text.Trim();
            foreach (var item in recent)
            {
                if (!item.Text.Contains(match, StringComparison.OrdinalIgnoreCase) && !item.Result.Contains(match, StringComparison.OrdinalIgnoreCase) &&
                    !item.Route.Contains(match, StringComparison.OrdinalIgnoreCase)) continue;
                var entry = Ui.Text(item.Text, 15, Microsoft.UI.Text.FontWeights.SemiBold, wrap: false);
                entry.TextTrimming = TextTrimming.CharacterEllipsis;
                var label = Ui.Stack(2, Ui.WithAction(entry, Ui.Caption(item.Route), 8));
                if (item.Result.Length > 0)
                    label.Children.Add(Ui.Text(item.Result.Replace('\n',' '), 13, null, Ui.Secondary, false));
                var button = new Button
                {
                    Content = label, HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(9, 5, 9, 5),
                };
                var shortText = item.Text.Length > 42 ? item.Text[..42] + "…" : item.Text;
                Ui.AutomationName(button, "历史查询 " + shortText);
                button.Click += (_, _) =>
                {
                    var index = recent.IndexOf(item);
                    CloseHistory();
                    if (index >= 0) BrowseTo(index);
                };
                var remove = Ui.IconButton("\uE74D", "删除查询 " + shortText, () =>
                {
                    var index = recent.IndexOf(item);
                    if (index < 0) return;
                    recent.RemoveAt(index);
                    if (position == index) position = -1;
                    else if (position > index) position--;
                    UpdateArrows();
                    if (persistQueries) StoreHistory();
                    Refresh();
                }, 14);
                list.Children.Add(Ui.WithAction(button, Ui.Row(4, Star(item, shortText), remove), 4));
            }
            counting.Text = $"{list.Children.Count} 条 · 最多保留 {MaxQueries} 条";
            if (list.Children.Count == 0) list.Children.Add(Ui.Body2(recent.Count > 0 ? "没有匹配的记录" : "还没有查词历史"));
        }
        search.TextChanged += (_, _) => Refresh();
        void ChangeRecord(object sender, RoutedEventArgs args) { recordQueries = record.IsChecked == true; HistoryStatus(); StoreHistory(); }
        void ChangePersistence(object sender, RoutedEventArgs args) { persistQueries = keep.IsChecked == true; HistoryStatus(); StoreHistory(); }
        record.Checked += ChangeRecord;
        record.Unchecked += ChangeRecord;
        keep.Checked += ChangePersistence;
        keep.Unchecked += ChangePersistence;
        clear.Click += (_, _) =>
        {
            if (!confirm)
            {
                confirm = true;
                clear.Content = Ui.Text("确认清空全部");
                Ui.AutomationName(clear, "确认清空全部");
                return;
            }
            recent.Clear();
            position = -1;
            UpdateArrows();
            StoreHistory();
            Refresh();
        };
        var close = Ui.IconButton("\uE711", "关闭查词历史", CloseHistory, 14);
        var tools = Ui.WithAction(search, Ui.Row(5, clear, close), 8);
        historyHost.Child = Ui.Card(Ui.Stack(8, tools, resume, view,
            Ui.Wrap(11, record, keep, counting)), 12);
        historyHost.Visibility = Visibility.Visible;
        search.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Escape) return;
            e.Handled = true; CloseHistory(); field.FocusInput();
        };
        Refresh();
        search.DispatcherQueue.TryEnqueue(() => { if (search.IsLoaded) search.Focus(FocusState.Programmatic); });
    }
}
