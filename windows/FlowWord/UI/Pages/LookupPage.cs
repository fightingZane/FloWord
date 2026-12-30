using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace FlowWord.UI.Pages;

// 首页与查词页共用输入体验。输入预览只读本机词典，回车或点击查找才会提交查询。
internal sealed class LookupInput
{
    private readonly TextBox input = new()
    {
        PlaceholderText = "输入单词、短语或整句",
        FontSize = 17, MinHeight = 42, MaxHeight = 130, Padding = new Thickness(12, 8, 12, 8),
        AcceptsReturn = false, TextWrapping = TextWrapping.Wrap,
    };
    private readonly TextBlock preview = Ui.Body2("");
    private readonly Button go;
    private readonly Action<string> onSubmit;
    private int revision;
    private string submitted = "";
    public StackPanel Root { get; }
    public bool Empty => string.IsNullOrWhiteSpace(input.Text);
    public string Text => input.Text;

    public void RestoreDraft(string text)
    {
        submitted = "";
        input.Text = text;
        input.Focus(FocusState.Programmatic);
        input.Select(text.Length, 0);
    }
    public event Action? Edited;

    public LookupInput(string label, Action<string> submit)
    {
        onSubmit = submit;
        Ui.AutomationName(input, label);
        ToolTipService.SetToolTip(input, "Ctrl + K 聚焦输入框，回车查找，Esc 清空");
        go = Ui.Button("查找", "\uE721", Submit, accent: true);
        go.MinHeight = 42;
        go.IsEnabled = false;
        preview.Visibility = Visibility.Collapsed;
        preview.MaxLines = 2;
        preview.TextTrimming = TextTrimming.CharacterEllipsis;
        var outline = new Border { CornerRadius = new CornerRadius(8), Child = go };
        void ShowOutline()
        {
            outline.BorderBrush = go.IsEnabled ? null : Ui.Secondary;
            outline.BorderThickness = new Thickness(1);
            go.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        go.IsEnabledChanged += (_, _) => ShowOutline();
        ShowOutline();
        Root = Ui.Stack(6, Ui.WithAction(input, outline, 8), preview);
        input.TextChanged += (_, _) => OnChanged();
        input.KeyDown += (_, args) =>
        {
            if (args.Key == VirtualKey.Enter) { args.Handled = true; if (!args.KeyStatus.WasKeyDown) Submit(); }
            else if (args.Key == VirtualKey.Escape && input.Text.Length > 0) { args.Handled = true; input.Text = ""; }
        };
    }

    public void FocusInput()
    {
        input.Focus(FocusState.Programmatic);
        input.SelectAll();
    }

    public void SetText(string text)
    {
        revision++;
        submitted = text;
        input.Text = text;
        go.IsEnabled = text.Length > 0;
        preview.Visibility = Visibility.Collapsed;
    }

    private void Submit()
    {
        var text = Regex.Replace(input.Text, @"\s+", " ").Trim();
        if (text.Length == 0) { FocusInput(); return; }
        SetText(text);
        onSubmit(text);
    }

    private async void OnChanged()
    {
        var current = ++revision;
        var value = input.Text.Trim();
        go.IsEnabled = value.Length > 0;
        preview.Visibility = Visibility.Collapsed;
        if (value.Length > 0 && value == submitted) return;
        submitted = "";
        Edited?.Invoke();
        if (value.Length is < 2 or > 80) return;
        await Task.Delay(140);
        if (current != revision || !input.IsLoaded || WordLookup.Local(value) is not { } result) return;
        preview.Text = $"{result.Word}   ·   {result.FirstSense}";
        preview.Visibility = Visibility.Visible;
    }
}

// 查词页只保留一处输入。外部查询重新自动判别，页内操作保留用户手选模式。
internal sealed partial class LookupPage : AppPage
{
    private readonly LookupInput field;
    private readonly ComboBox mode = new() { MinWidth = 116, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly StackPanel results = Ui.Stack(12);
    private readonly ScrollViewer scroll;
    private readonly Button history, older, newer;
    private int position = -1;
    private Query? unsent;
    private readonly DirectionPicker direction = new("native.lookupDirection", "查词");
    private CancellationTokenSource? translating;
    private string translated = "";
    private Query? activeQuery;
    private readonly TextBlock modeHint = Ui.Caption("");
    private int version;
    private SentenceView? sentence;
    internal sealed record LocalSentence(string Text);

    public LookupPage()
    {
        field = new LookupInput("查词或翻译输入", text => Run(text));
        field.Edited += () =>
        {
            position = -1;
            unsent = null;
            activeQuery = null;
            direction.Preview(field.Text);
            UpdateArrows();
            if (results.Children.Count > 0) ClearResults();
            if (field.Empty) EmptyState();
        };
        direction.Input = () => field.Text;
        direction.Preview("");
        direction.Changed += swap =>
        {
            var text = swap && translated.Length > 0 ? translated : field.Text.Trim();
            direction.Preview(text);
            if (activeQuery is not null && text.Length > 0) Run(text);
        };
        mode.Items.Add("智能判断"); mode.Items.Add("查词"); mode.Items.Add("翻译整句"); mode.SelectedIndex = 0;
        Ui.AutomationName(mode, "查询模式");
        modeHint.Visibility = Visibility.Collapsed;
        mode.SelectionChanged += (_, _) => RefreshMode();
        history = Ui.Button("查词历史", "\uE81C", ShowHistory);
        LoadHistory();
        HistoryStatus();
        older = BrowseButton("\uE72B", "上一条查询", VirtualKey.Left, 1);
        newer = BrowseButton("\uE72A", "下一条查询", VirtualKey.Right, -1);
        UpdateArrows();
        var heading = Ui.Title("查词与翻译");
        var tools = Ui.Row(5, older, newer, history, mode);
        var title = Ui.WithAction(heading, tools);
        title.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        title.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        title.SizeChanged += (_, e) =>
        {
            var narrow = e.NewSize.Width < 520;
            Grid.SetColumnSpan(heading, narrow ? 2 : 1);
            Grid.SetColumn(tools, narrow ? 0 : 1);
            Grid.SetColumnSpan(tools, narrow ? 2 : 1);
            Grid.SetRow(tools, narrow ? 1 : 0);
            title.RowSpacing = narrow ? 8 : 0;
        };
        scroll = Ui.PageScroll(Ui.Stack(14, title, direction.Root, field.Root, modeHint, historyHost, results), 820);
        Content = scroll;
        EmptyState();
    }

    private Button BrowseButton(string icon, string label, VirtualKey key, int step)
    {
        var button = Ui.IconButton(icon, label, () => BrowseTo(position + step), 15);
        var shortcut = key == VirtualKey.Left ? "Alt + ←" : "Alt + →";
        ToolTipService.SetToolTip(button, label + "　" + shortcut);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAcceleratorKey(button, shortcut);
        button.KeyboardAccelerators.Add(new KeyboardAccelerator { Key = key, Modifiers = VirtualKeyModifiers.Menu });
        return button;
    }

    private void UpdateArrows()
    {
        older.IsEnabled = position + 1 < recent.Count;
        newer.IsEnabled = position > 0 || position == 0 && unsent is not null;
    }

    private void RestoreMode(int index)
    {
        activeQuery = null;
        mode.SelectedIndex = index;
    }

    private static string ViewFor(Query entry, int index)
    {
        var pair = entry.Pair;
        var manual = entry.Direction.Source != TextDirection.Auto || entry.Direction.Target != TextDirection.Auto;
        var canLearn = !pair.ChineseSource && pair.ChineseTarget && LearningLanguages.Enabled.Contains(pair.Source) &&
            (LearningLanguages.Forced is null || LearningLanguages.Forced == pair.Source);
        return LookupMode.Resolve(index, entry.Text, canLearn, manual);
    }

    private void RefreshMode()
    {
        var index = mode.SelectedIndex;
        if (activeQuery is not { } entry || !LookupMode.CanRefresh(entry.Text, field.Text, index)) return;
        if (entry.Mode == index) { modeHint.Visibility = Visibility.Collapsed; return; }
        var view = ViewFor(entry, index);
        if (view != entry.View)
        {
            // Run 会先取消上一张卡的请求，迟到的结果由版本检查挡住。
            Run(entry.Text);
            return;
        }
        // 智能判断和手选模式可能本来就指向同一张卡，此时复用内容，不重复计费。
        modeHint.Text = view switch
        {
            "term" => "当前结果已按词语查询",
            "sentence" => "当前结果已按整句处理",
            _ => "当前语言组合按互译处理",
        };
        modeHint.Visibility = Visibility.Visible;
    }

    // 历史菜单和方向键共用一个游标，切换时不把未提交的输入写进查询记录。
    private void BrowseTo(int next)
    {
        if (next < 0)
        {
            if (unsent is not { } draft) return;
            position = -1;
            unsent = null;
            RestoreMode(draft.Mode);
            direction.Set(draft.Direction);
            direction.Preview(draft.Text);
            ClearResults();
            field.RestoreDraft(draft.Text);
            UpdateArrows();
            return;
        }
        if (next >= recent.Count) return;
        if (position < 0) unsent = new Query(field.Text, mode.SelectedIndex, direction.Value);
        position = next;
        var item = recent[position];
        RestoreMode(item.Mode);
        direction.Set(item.Direction.Resolve(item.Text) == item.Pair ? item.Direction : item.Pair);
        Run(item.Text, remember: false, restored: item);
        UpdateArrows();
    }

    internal string Draft => this.field.Text;
    internal void RestoreDraft(string draft) => field.RestoreDraft(draft);
    public void FocusInput() { CloseHistory(); field.FocusInput(); }

    public override void Shown(object? parameter)
    {
        if (parameter is LocalSentence local)
        {
            RestoreMode(LookupMode.Sentence);
            Run(local.Text, false);
        }
        else if (parameter is string text && !string.IsNullOrWhiteSpace(text))
        {
            RestoreMode(LookupMode.Smart);
            Run(Regex.Replace(text, @"\s+", " ").Trim());
        }
        else DispatcherQueue.TryEnqueue(FocusInput);
    }

    private void EmptyState()
    {
        var capture = Ui.Button("开始框选", "\uE7A8", () => _ = App.Capture.Start(hideMain: true));
        var paste = Ui.Button("翻译剪贴板", "\uE8C8", () => _ = ClipboardTools.Translate());
        results.Children.Add(Ui.Card(Ui.Stack(10, Ui.Strong("从屏幕或剪贴板取词", 16),
            Ui.Body2("英语单词可直接预览释义，离线时也能用中文查英文。查整句时，点词看含义。"),
            Ui.Wrap(8, capture, paste)), 20));
    }

    private void ClearResults()
    {
        version++;
        modeHint.Visibility = Visibility.Collapsed;
        translating?.Cancel();
        translating = null;
        translated = "";
        sentence?.Cancel();
        sentence = null;
        results.Children.Clear();
        scroll.ChangeView(null, 0, null, true);
    }

    private void Run(string text, bool translate = true, bool remember = true, Query? restored = null)
    {
        CloseHistory();
        ClearResults();
        field.SetText(text);
        direction.Preview(text);
        activeQuery = null;
        var current = version;
        if (text.Length > 2000)
        {
            results.Children.Add(Ui.Body2("内容超过 2,000 个字符，请分成几段再查。原文已保留。"));
            return;
        }
        var entry = restored ?? new Query(text, mode.SelectedIndex, direction.Value);
        var pair = entry.Pair;
        if (entry.View.Length == 0) entry.View = translate ? ViewFor(entry, mode.SelectedIndex) : "sentence";
        if (translate) activeQuery = entry;
        if (remember)
        {
            unsent = null;
            if (translate && recordQueries) Remember(entry);
            else { position = -1; UpdateArrows(); }
        }
        if (entry.View == "translation")
        {
            _ = RenderTranslation(entry, pair, current, restored is not null);
            return;
        }
        if (entry.View == "sentence")
        {
            // 共用划词卡的取消、离线和重试逻辑，保存时只读成功译文，绝不从提示文字回填词本
            sentence = new SentenceView { Tag = "查词与翻译", LookupSentence = true, FontSize = 21, Caption = "点击原文中的单词查义" };
            results.Children.Add(Ui.Card(Ui.Stack(18, sentence.Body, sentence.Footer), 22));
            sentence.Changed += () =>
            {
                if (version == current && sentence?.Translation is { Length: > 0 } result && result != translated)
                    RecordResult(entry, result);
            };
            sentence.SetText(text, translate && restored is null, language: pair.Source, historyTranslation: entry.Result);
            translated = entry.Result;
        }
        else
        {
            if (WordInSentence.Split(text, Core.LearningLanguages.Forced ?? Core.LearningLanguages.Primary).Count > 1)
            {
                sentence = new SentenceView { Tag = "查词与翻译", LookupSentence = true, PhraseHeading = true };
                sentence.SetText(text, false);
            }
            if (WordLookup.Local(text, pair.Source) is { } local)
            {
                entry.Dictionary = true;
                RecordResult(entry, local.FirstSense);
            }
            else translated = entry.Result;
            results.Children.Add(LearningViews.WordDetails(text, Save, () => current == version,
                language: pair.Source, phraseHeading: sentence?.Body, historyMeaning: restored?.Result,
                rememberMeaning: result => { if (version == current) RecordResult(entry, result); }));
            if (AskPresets.IsTerm(text)) results.Children.Add(AskCard.Inline(text));
        }
        Motion.Enter(results.Children.Cast<UIElement>(), 8, 28, 180);
    }

    private async Task RenderTranslation(Query entry, TextDirection pair, int current, bool replay, ChineseLookup.Choice[]? options = null)
    {
        var text = entry.Text;
        var route = TextDirection.Name(pair.Source) + "  →  " + TextDirection.Name(pair.Target);
        var body = Ui.Stack(12, Ui.Caption(route));
        results.Children.Add(Ui.Card(body, 20));
        if (pair.Source == pair.Target)
        {
            body.Children.Add(Ui.Body2("原文和译文语言相同，换一个目标语言就能翻译。"));
            return;
        }
        if (replay && entry.Result.Length == 0)
        {
            body.Children.Add(Ui.WithAction(Ui.Body2("这条记录没有保存译文。"), Ui.Button("重新查询", click: () => Run(text))));
            return;
        }
        using var request = new CancellationTokenSource();
        translating = request;
        var offline = !App.Settings.Flag("flowword.onlineTranslation.v1");
        var reverse = pair.ChineseSource && pair.Target == "en" && (replay ? entry.Dictionary : offline);
        var pending = Ui.WithAction(Ui.Body2(reverse ? "正在查本机词典…" : "正在翻译…"), Ui.Link("停止", request.Cancel));
        body.Children.Add(pending);
        try
        {
            var result = entry.Result;
            if (reverse)
            {
                options ??= await ChineseLookup.Find(text, request.Token);
                if (result.Length == 0)
                {
                    if (options.Length == 0) throw new InvalidOperationException("本机词典没有完整匹配。可试试更短的中文词语，或开启联网翻译整句。");
                    result = options[0].Word;
                    entry.Dictionary = true;
                }
            }
            else if (result.Length == 0)
            {
                if (offline && pair.Source == "en" && pair.ChineseTarget && WordLookup.Local(text, "en") is { } local)
                {
                    result = TextDirection.Chinese(local.Meaning, pair.Target);
                    entry.Dictionary = true;
                }
                else result = await pair.Translate(text, request.Token);
            }
            if (version != current || request.IsCancellationRequested) return;
            RecordResult(entry, result);
            if (pair.ChineseSource && !pair.ChineseTarget && result.Length <= 2000)
            {
                var main = InteractiveLine(result, pair.Target);
                Ui.AutomationName(main, "译文 " + result);
                body.Children.Add(main);
            }
            else
            {
                var main = Ui.Text(result, 23, Microsoft.UI.Text.FontWeights.SemiBold);
                main.IsTextSelectionEnabled = true;
                Ui.AutomationName(main, "译文 " + result);
                body.Children.Add(main);
            }
            if (entry.Dictionary)
            {
                var sense = options?.FirstOrDefault(item => item.Word == result)?.Gloss;
                body.Children.Add(Ui.Body2(sense is null ? "离线词典" : "离线参考 · " + sense));
            }
            var copy = Ui.Button("复制译文", "\uE8C8", () => { ClipboardGrab.WriteText(result); App.Shell?.Notice("译文已复制", false); });
            var actions = Ui.Wrap(8, copy);
            if (!pair.ChineseTarget) actions.Children.Add(LearningViews.SpeakButton(result, pair.Target));
            if (!pair.ChineseSource || !pair.ChineseTarget)
            {
                var term = pair.ChineseSource ? result : text;
                var meaning = pair.ChineseSource ? text : result;
                var code = pair.ChineseSource ? pair.Target : pair.Source;
                if (term.Length <= 2000)
                    actions.Children.Add(SaveAction(term, meaning, code, current));
            }
            body.Children.Add(actions);
            if (options is { Length: > 1 })
            {
                var alternatives = Ui.Stack(4, Ui.Caption("其他译法 · 点选后可朗读或收藏"));
                foreach (var option in options.Where(option => option.Word != result))
                {
                    var choose = Ui.Link(option.Word, () =>
                    {
                        if (version != current) return;
                        ClearResults();
                        RecordResult(entry, option.Word);
                        _ = RenderTranslation(entry, pair, version, true, options);
                    });
                    Ui.AutomationName(choose, "选择译法 " + option.Word);
                    var hint = Ui.Body2(option.Gloss);
                    hint.MaxLines = 2;
                    hint.TextTrimming = TextTrimming.CharacterEllipsis;
                    choose.MinWidth = 114;
                    choose.HorizontalContentAlignment = HorizontalAlignment.Left;
                    var row = new Grid { ColumnSpacing = 10 };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    row.ColumnDefinitions.Add(new ColumnDefinition());
                    Grid.SetColumn(hint, 1);
                    row.Children.Add(choose);
                    row.Children.Add(hint);
                    alternatives.Children.Add(row);
                }
                results.Children.Add(Ui.Card(alternatives, 16));
            }
        }
        catch (Exception error)
        {
            if (version != current || request.IsCancellationRequested) return;
            body.Children.Add(Ui.Body2(error.Message));
            body.Children.Add(Ui.Wrap(12, Ui.Link("重试", () => Run(text)), Ui.Link("翻译设置", () => App.Shell?.Open("settings", "model"))));
        }
        finally
        {
            if (translating == request)
            {
                translating = null;
                body.Children.Remove(pending);
                if (request.IsCancellationRequested)
                    body.Children.Add(Ui.WithAction(Ui.Caption("翻译已停止"), Ui.Link("重试", () => Run(text))));
            }
        }
        if (version == current && !pair.ChineseSource)
            results.Children.Add(Ui.Card(Ui.Stack(8, Ui.Caption("原文 · 点词查义"), InteractiveLine(text, pair.Source)), 18));
    }

    private StackPanel InteractiveLine(string text, string language)
    {
        sentence = new SentenceView { Tag = "查词与翻译", LookupSentence = true, PhraseHeading = true };
        sentence.SetText(text, false, language: language);
        return sentence.Body;
    }

    internal JsonObject TestStatus(JsonObject command)
    {
        if (command["source"] is not null && command["target"] is not null)
            direction.TestSelection(command["source"]!.ToString(), command["target"]!.ToString());
        return new JsonObject
        {
            ["ok"] = true, ["text"] = field.Text, ["direction"] = direction.Value.ToJson(),
            ["target"] = direction.Value.Resolve(field.Text).Target, ["result"] = translated,
            ["count"] = recent.Count, ["saved"] = persistQueries, ["record"] = recordQueries,
            ["working"] = translating is not null, ["global"] = LearningLanguages.Current(),
        };
    }

    private static string KindOf(string text) => text.Length > 150 || Regex.IsMatch(text, @"[.!?。！？]$") ?
        "sentence" : text.Contains(' ') ? "phrase" : "word";

    private Button SaveAction(string term, string meaning, string code, int current)
    {
        var kind = KindOf(term);
        var add = Ui.Button("加入单词本", "\uE734");
        string? savedId = null;
        bool writing = false;
        async Task Refresh()
        {
            if (writing) return;
            add.IsEnabled = false;
            var state = await App.Engine.Send(new JsonObject { ["type"] = "DESKTOP_BOOK_ENTRY", ["kind"] = kind,
                ["text"] = term, ["language"] = code });
            if (version != current) return;
            savedId = state["entry"]?["id"]?.ToString();
            var label = savedId is null ? "加入单词本" : "查看已收藏词条";
            add.Content = Ui.Row(6, Ui.Icon(savedId is null ? "\uE734" : "\uE735", 15), Ui.Text(label));
            Ui.AutomationName(add, label);
            add.IsEnabled = true;
        }
        add.Loaded += async (_, _) => await Refresh();
        add.Click += async (_, _) =>
        {
            if (writing || current != version) return;
            if (savedId is { } id) { App.Shell?.Open("wordbook", new WordbookPage.EntryTarget(id, term, code)); return; }
            writing = true;
            add.IsEnabled = false;
            try { await Save(term, meaning, kind, code); }
            finally { writing = false; if (current == version) await Refresh(); }
        };
        return add;
    }

    private static async Task<bool> Save(string text, string meaning, string kind, string language)
    {
        var entry = new JsonObject
        {
            ["kind"] = kind, ["text"] = text, ["lemma"] = text, ["language"] = language,
            ["translation"] = meaning, ["partOfSpeech"] = "未分类", ["contexts"] = new JsonArray(),
        };
        var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_SAVE", ["entry"] = entry, ["fillMissingMeaning"] = true });
        var ok = result["ok"]?.GetValue<bool>() == true;
        if (!ok) App.Shell?.Notice(result["error"]?.ToString() ?? "收藏失败，请重试", true);
        return ok;
    }
}
