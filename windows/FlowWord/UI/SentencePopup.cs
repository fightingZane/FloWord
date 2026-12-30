using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FlowWord.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace FlowWord.UI;

// 框选结果和视频字幕使用相同的语言、正文、重点词与整段问答。语言设置只有一份，保存在原有设置项内。
internal sealed partial class SentenceView
{
    public bool HasPopupTools { get; init; }
    public Func<Task<bool>>? RecognizeAgain { get; set; }
    public Func<Task>? BeforeQuestion { get; set; }
    public Action? FocusTop { get; set; }
    public bool ManuallyEdited { get; private set; }
    private Grid? toolbar;
    private Button? sourceChoice, targetChoice;
    private Grid? sourceMenu;
    private readonly Dictionary<string, Button> sourceButtons = new();
    private Button? askButton;
    private bool changing, askVisible, showAll, annotate, detached;
    private string preference = "", expanded = "";
    private AskView? question;
    private int questionPage;
    private readonly Dictionary<int, AskView> pageQuestions = new();
    private Dictionary<int, string> pendingDrafts = new();
    private Button? previousPage, nextPage;
    private int pageCount;
    public Grid Toolbar => toolbar ??= MakeToolbar();

    private string? Detected() => text.Length == 0 ? null :
        LearningLanguageDetector.Detect(text, LearningLanguages.Enabled, LearningLanguages.Primary, LearningLanguages.Detect);

    private Grid MakeToolbar()
    {
        var bar = new Grid { Padding = new Thickness(12, 2, 12, 10), ColumnSpacing = 6 };
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sourceMenu = new Grid { Margin = new Thickness(0, 8, 0, 0), RowSpacing = 5, ColumnSpacing = 5, Visibility = Visibility.Collapsed };
        for (var i = 0; i < 4; i++) sourceMenu.ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i < 2; i++) sourceMenu.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        void AddChoice(string code, string name)
        {
            var option = new Button
            {
                Content = name, Padding = new Thickness(3, 4, 3, 4), MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 13,
            };
            Ui.AutomationName(option, "原文选择 " + name);
            option.Click += async (_, _) =>
            {
                sourceMenu.Visibility = Visibility.Collapsed;
                Changed?.Invoke();
                await SelectedLanguage(code, true);
            };
            Grid.SetColumn(option, sourceButtons.Count % 4);
            Grid.SetRow(option, sourceButtons.Count / 4);
            sourceButtons[code] = option;
            sourceMenu.Children.Add(option);
        }
        AddChoice("auto", "自动识别");
        foreach (var item in LearningLanguages.All) AddChoice(item.Code, item.Name);
        Grid.SetRow(sourceMenu, 1); Grid.SetColumnSpan(sourceMenu, 4); bar.Children.Add(sourceMenu);
        sourceChoice = Selector("原文语言");
        targetChoice = Selector("译文语言");
        sourceChoice.Click += (_, _) =>
        {
            sourceMenu.Visibility = sourceMenu.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            Changed?.Invoke();
        };
        targetChoice.Click += async (_, _) =>
        {
            sourceMenu.Visibility = Visibility.Collapsed;
            await SelectedLanguage(LearningLanguages.Target == "zh-CN" ? "zh-TW" : "zh-CN", false);
        };
        ToolTipService.SetToolTip(sourceChoice, "选择原文语言并同步到主学语言。自动识别只在已选语言中判断。");
        ToolTipService.SetToolTip(targetChoice, "点击切换简体 / 繁體，框选、字幕及全局设置同步");
        var arrow = Ui.Icon("\uE72A", 12, Ui.Secondary);
        askButton = Ui.Button("问 AI", null, () => _ = ToggleQuestion());
        askButton.Padding = new Thickness(10, 4, 10, 4);
        Grid.SetColumn(arrow, 1); Grid.SetColumn(targetChoice, 2); Grid.SetColumn(askButton, 3);
        bar.Children.Add(sourceChoice); bar.Children.Add(arrow); bar.Children.Add(targetChoice); bar.Children.Add(askButton);
        bar.Loaded += (_, _) =>
        {
            App.Settings.Changed -= SettingsChanged;
            App.Settings.Changed += SettingsChanged;
            UpdateToolbar();
        };
        bar.Unloaded += (_, _) => App.Settings.Changed -= SettingsChanged;
        return bar;
    }

    private static Button Selector(string label)
    {
        var button = new Button
        {
            MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(9, 5, 9, 5),
        };
        Ui.AutomationName(button, label);
        return button;
    }

    private static string Preference => $"{LearningLanguages.Detect}:{LearningLanguages.Primary}:{LearningLanguages.Target}";

    private void UpdateToolbar()
    {
        if (detached || sourceChoice is null || targetChoice is null || askButton is null) return;
        preference = Preference;
        var code = LearningLanguages.Forced ?? "auto";
        var sourceLabel = code != "auto" ? LearningLanguages.Find(code).Name :
            Language is { } current ? $"自动 · {LearningLanguages.Find(current).Name}" : "自动识别";
        sourceChoice.Content = Ui.WithAction(Ui.Text(sourceLabel, 13, wrap: false), Ui.Icon("\uE70D", 12, Ui.Secondary), 4);
        targetChoice.Content = Ui.WithAction(Ui.Text(LearningLanguages.Target == "zh-TW" ? "繁體中文" : "简体中文", 13, wrap: false),
            Ui.Icon("\uE8AB", 13, Ui.Secondary), 4);
        sourceChoice.Tag = code;
        targetChoice.Tag = LearningLanguages.Target;
        foreach (var (key, option) in sourceButtons)
        {
            if (key == code) option.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
            else option.ClearValue(FrameworkElement.StyleProperty);
            option.IsEnabled = !changing && !editing;
        }
        sourceChoice.IsEnabled = targetChoice.IsEnabled = !changing && !editing && status != "recognizing";
        askButton.IsEnabled = status == "ready" && !editing && !changing && text.Length > 0;
        var label = askVisible ? "返回" : "问 AI";
        askButton.Content = Ui.Row(5, AskCard.Sparkle(14), Ui.Text(label, 13, FontWeights.SemiBold, Ui.Accent));
        Ui.AutomationName(askButton, askVisible ? (QuestionFirst ? "查看原文" : "返回译文") : "问 AI");
        ToolTipService.SetToolTip(askButton, askVisible ? "收起问答，保留本句会话" : "带入这段原文，点问题或按回车才发送");
    }

    internal void DetachPopup()
    {
        detached = true;
        App.Settings.Changed -= SettingsChanged;
        Cancel();
    }

    private void SettingsChanged(JsonObject patch)
    {
        if (detached || !patch.ContainsKey(LearningLanguages.Key)) return;
        Body.DispatcherQueue.TryEnqueue(() =>
        {
            if (!detached && !changing && Body.IsLoaded && preference != Preference) RefreshLanguage();
        });
    }

    private async Task SelectedLanguage(string code, bool isSource)
    {
        if (detached || changing || editing) return;
        if (code == (isSource ? LearningLanguages.Forced ?? "auto" : LearningLanguages.Target)) return;
        changing = true;
        var version = textVersion;
        var resume = CaptureDrafts();
        var refreshTranslation = TranslateRequested || translation.Length > 0 || translating;
        var retry = isSource && RecognizeAgain is not null && !ManuallyEdited;
        sourceChoice!.IsEnabled = targetChoice!.IsEnabled = askButton!.IsEnabled = false;
        try
        {
            if (isSource) await LearningLanguages.SelectSource(code);
            else await LearningLanguages.SelectTarget(code);
            if (detached || version != textVersion) return;
            if (retry)
            {
                if (!await RecognizeAgain!() || detached) return;
                if (IsReady) RestoreDrafts(resume);
            }
            else RefreshLanguage();
            if (detached) return;
            if (refreshTranslation && IsReady && !TranslateRequested && App.Settings.Flag("flowword.onlineTranslation.v1")) _ = Translate();
        }
        catch (Exception failure) { if (!detached && version == textVersion) { notice = "切换失败，" + failure.Message; Render(); } }
        finally { changing = false; UpdateToolbar(); }
    }

    // 其他已打开的卡片同步选择、撤销旧结果，但不会因为用户操作另一张卡而自动发送文字。
    private void RefreshLanguage()
    {
        if (editing || status != "ready") { UpdateToolbar(); return; }
        var resume = CaptureDrafts();
        var edited = ManuallyEdited;
        var current = text;
        var context = Context;
        if (units.Count > 0) SetLayout(new OcrLayoutResult(current, new List<OcrUnit>(units), displayMode), false, context, LearningLanguages.Forced);
        else SetText(current, false, context, LearningLanguages.Forced);
        ManuallyEdited = edited;
        RestoreDrafts(resume);
    }

    // 切换语言只保留未发送的问题。历史答案仍属于原来的语言和段落，不带入新请求。
    private sealed record DraftSnapshot(int Page, bool Visible, Dictionary<int, string> Values);

    private DraftSnapshot CaptureDrafts()
    {
        var drafts = new Dictionary<int, string>(pendingDrafts);
        foreach (var (index, session) in pageQuestions)
            if (session.Draft.Length > 0) drafts[index] = session.Draft;
        return new(questionPage, askVisible, drafts);
    }

    private void RestoreDrafts(DraftSnapshot snapshot)
    {
        pendingDrafts = snapshot.Values;
        questionPage = snapshot.Page;
        if (snapshot.Visible) { askVisible = true; Render(); }
    }

    private void CancelReading()
    {
        CloseWord();
        excerptDialog?.Hide();
        foreach (var session in pageQuestions.Values)
        {
            session.Changed -= QuestionChanged;
            session.Cancel();
        }
        pageQuestions.Clear();
        pendingDrafts.Clear();
        previousPage = nextPage = null;
        question = null; questionPage = 0; askVisible = false;
        expanded = ""; showAll = false;
        if (sourceMenu is not null) sourceMenu.Visibility = Visibility.Collapsed;
    }

    internal bool QuestionFirst { get; set; }

    internal void FocusQuestionInput()
    {
        if (MainWindow.NoActivateTest) return;
        var current = textVersion;
        Body.DispatcherQueue.TryEnqueue(() =>
        {
            if (Body.IsLoaded && !detached && askVisible && current == textVersion) question?.FocusQuestion();
        });
    }

    // 仅进入输入状态。进入提问框不会发送翻译、识别图片或自动调用模型。
    internal void OpenQuestion(bool explain = false)
    {
        if (!IsReady || detached || editing || changing) return;
        CloseWord();
        askVisible = true;
        Render();
        FocusTop?.Invoke();
        if (explain && pageCount == 1 && question is not null) _ = question.ExplainPassage();
        else FocusQuestionInput();
    }

    private async Task ToggleQuestion()
    {
        if (!IsReady || changing || editing) return;
        var current = textVersion;
        if (!askVisible && BeforeQuestion is not null) await BeforeQuestion();
        if (detached || current != textVersion || !IsReady || editing) return;
        if (sourceMenu is not null) sourceMenu.Visibility = Visibility.Collapsed;
        CloseWord();
        askVisible = !askVisible;
        Render();
        FocusTop?.Invoke();
        if (askVisible) FocusQuestionInput();
    }

    // 保留完整原文。分段问答与选段收藏分别受服务和词本的单次长度限制。
    private static List<string> SplitPassage(string text, int limit)
    {
        var pages = new List<string>();
        for (var start = 0; start < text.Length;)
        {
            var end = Math.Min(text.Length, start + limit);
            if (end < text.Length)
            {
                // 优先在靠近上限的句末或空格断开，连续无空格的文字也不会截断代理对。
                var boundary = text.LastIndexOfAny(['\n', '.', '!', '?', '。', '！', '？'], end - 1, 480);
                if (boundary < 0) boundary = text.LastIndexOfAny([' ', '\t'], end - 1, 480);
                if (boundary >= start) end = boundary + 1;
                if (char.IsHighSurrogate(text[end - 1])) end--;
            }
            pages.Add(text[start..end]);
            start = end;
        }
        return pages;
    }

    private string PassageLanguage(string original) =>
        LearningLanguages.Forced ?? LearningLanguageDetector.Detect(original, LearningLanguages.Enabled,
            LearningLanguages.Primary, LearningLanguages.Detect) ?? Language ?? LearningLanguages.Primary;

    private void RenderQuestions()
    {
        var pages = SplitPassage(text, 6000);
        if (pages.Count == 0) return;
        questionPage = Math.Clamp(questionPage, 0, pages.Count - 1);
        var original = pages[questionPage];
        pageCount = pages.Count;
        if (!pageQuestions.TryGetValue(questionPage, out question))
        {
            question = new AskView(inline: true, passage: true);
            question.Open(original, "", Source, pages.Count > 1 ? PassageLanguage(original) : Language ?? LearningLanguages.Primary);
            if (pendingDrafts.Remove(questionPage, out var draft)) question.Draft = draft;
            question.Changed += QuestionChanged;
            pageQuestions.Add(questionPage, question);
        }
        var excerpt = Ui.Text(original, 15, FontWeights.SemiBold);
        excerpt.MaxLines = 4; excerpt.TextTrimming = TextTrimming.CharacterEllipsis;
        var title = Ui.Caption(pages.Count == 1 ? $"当前原文 · {original.Length} 字符" : $"仅发送第 {questionPage+1} / {pages.Count} 段");
        var expand = Ui.Link("展开原文", () => { excerpt.MaxLines = excerpt.MaxLines == 0 ? 4 : 0; });
        expand.Click += (_, _) => expand.Content = excerpt.MaxLines == 0 ? "收起原文" : "展开原文";
        var source = Ui.Stack(6, original.Length > 95 ? Ui.WithAction(title, expand) : title, excerpt);
        if (pages.Count > 1)
        {
            previousPage = Ui.Button("上一段", null, () => QuestionPart(-1));
            nextPage = Ui.Button("下一段", null, () => QuestionPart(1));
            UpdatePaging();
            source.Children.Add(Ui.Row(8, previousPage, nextPage));
        }
        Body.Children.Add(Ui.Card(source, 12));
        Body.Children.Add(question.InlineElement!);
    }

    private ContentDialog? excerptDialog;
    private readonly record struct Excerpt(string Text, int Start);

    // 保留原文坐标，同一句出现在两段时也能按用户选择的位置找译文。
    private List<Excerpt> ExcerptChoices()
    {
        var choices = new List<Excerpt>();
        var cursor = 0;
        var parts = text.Length > EntryLimit ? SplitPassage(text, EntryLimit) : units.Select(unit => unit.Text);
        foreach (var part in parts)
        {
            var start = cursor < 0 ? -1 : text.IndexOf(part, cursor, StringComparison.Ordinal);
            cursor = start < 0 ? -1 : start + part.Length;
            var value = part.Trim();
            if (value.Length > 0) choices.Add(new(value, start < 0 ? -1 : start + part.Length - part.TrimStart().Length));
        }
        return choices;
    }

    private string ExcerptMeaning(Excerpt selection)
    {
        if (selection.Start < 0) return "";
        var cursor = 0;
        foreach (var unit in units)
        {
            var start = text.IndexOf(unit.Text, cursor, StringComparison.Ordinal);
            if (start < 0 || start > selection.Start) break;
            if (start == selection.Start && unit.Text == selection.Text && blockTranslations.TryGetValue(unit.Id, out var zh)) return zh;
            cursor = start + unit.Text.Length;
        }
        return "";
    }

    // 单条词本最多容纳 2,000 个字符。只写入用户确认的一段或其中选中的文字，绝不自动批量收藏。
    private async Task SaveExcerpt()
    {
        if (excerptDialog is not null || Body.XamlRoot is not { } root || !IsReady) return;
        var version = textVersion;
        var pages = ExcerptChoices();
        if (pages.Count == 0) return;
        var index = 0;
        var preview = new TextBox
        {
            TextWrapping = TextWrapping.Wrap, IsReadOnly = true, AcceptsReturn = true,
            Height = Math.Clamp(root.Size.Height - 320, 88, 235),
        };
        Ui.AutomationName(preview, "要收藏的原文");
        var count = Ui.Caption("");
        var previous = Ui.Button("上一段", null, null);
        var next = Ui.Button("下一段", null, null);
        previous.Click += (_, _) => ShowPart(index - 1);
        next.Click += (_, _) => ShowPart(index + 1);
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = "选段收藏", PrimaryButtonText = "收藏这段", CloseButtonText = "取消",
            Content = Ui.Stack(10, Ui.Row(8, previous, count, next), preview, Ui.Body2("可选中其中几句单独收藏。选段不附整张截图。")),
        };
        void ShowPart(int page)
        {
            index = Math.Clamp(page, 0, pages.Count - 1);
            preview.Text = pages[index].Text;
            preview.Select(0, 0);
            previous.IsEnabled = index > 0;
            next.IsEnabled = index + 1 < pages.Count;
            count.Text = $"{index + 1} / {pages.Count}";
        }
        preview.SelectionChanged += (_, _) =>
        {
            dialog.PrimaryButtonText = preview.SelectionLength == 0 ? "收藏这段" : "收藏选中内容";
            dialog.IsPrimaryButtonEnabled = preview.SelectionLength == 0 || !string.IsNullOrWhiteSpace(preview.SelectedText);
        };
        Excerpt? confirmed = null;
        dialog.PrimaryButtonClick += (_, _) =>
        {
            if (preview.SelectionLength == 0) { confirmed = pages[index]; return; }
            var selected = preview.SelectedText;
            var offset = preview.SelectionStart + selected.Length - selected.TrimStart().Length;
            confirmed = new Excerpt(selected.Trim(), pages[index].Start < 0 ? -1 : pages[index].Start + offset);
        };
        excerptDialog = dialog;
        try
        {
            ShowPart(0);
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || version != textVersion ||
                confirmed is not { Text.Length: > 0 } selection) return;
            var meaning = ExcerptMeaning(selection);
            var value = selection.Text;
            await Save(value, meaning, "sentence", "句子", value, meaning, PassageLanguage(value), includePicture: false);
        }
        catch (Exception error)
        {
            if (version == textVersion) { notice = "暂时无法选段，" + error.Message; Render(); }
        }
        finally { if (excerptDialog == dialog) excerptDialog = null; }
    }

    private void UpdatePaging()
    {
        if (previousPage is null || nextPage is null || question is null) return;
        previousPage.IsEnabled = questionPage > 0 && !question.Busy;
        nextPage.IsEnabled = questionPage + 1 < pageCount && !question.Busy;
    }

    private void QuestionChanged()
    {
        UpdatePaging();
        Changed?.Invoke();
    }

    private void QuestionPart(int step)
    {
        if (question?.Busy == true || changing || !askVisible) return;
        questionPage += step;
        Render();
        FocusTop?.Invoke();
    }

    internal void TestWordPointer(double x, double y) => wordTip?.CheckPointer(new Windows.Foundation.Point(x, y));

    private static JsonObject TestRect(Windows.Foundation.Rect rect) => new()
    {
        ["x"] = rect.X, ["y"] = rect.Y, ["width"] = rect.Width, ["height"] = rect.Height,
    };

    internal JsonObject PopupState() => new()
    {
        ["ok"] = true, ["text"] = text, ["translation"] = translation, ["language"] = Language,
        ["hasPicture"] = SavePicture is not null, ["hasSource"] = Source is not null,
        ["source"] = sourceChoice?.Tag?.ToString(),
        ["target"] = targetChoice?.Tag?.ToString(),
        ["sources"] = sourceButtons.Count, ["settings"] = LearningLanguages.Current(),
        ["changing"] = changing, ["ready"] = IsReady, ["translating"] = translating, ["error"] = error,
        ["expressions"] = expressions.Count, ["expanded"] = expanded, ["all"] = showAll,
        ["ask"] = askVisible, ["question"] = question?.State(),
        ["word"] = word is null ? null : new JsonObject
        {
            ["text"] = word.Hit.Word, ["sentence"] = word.Hit.Sentence, ["offset"] = word.Hit.Offset,
            ["language"] = word.Hit.Language, ["busy"] = word.Busy, ["meaning"] = word.Answer.Meaning,
            ["role"] = word.Answer.Role, ["dictionary"] = word.Definition?.Meaning ?? word.Answer.General,
            ["cached"] = word.Cached, ["model"] = word.FromModel, ["notice"] = word.Message,
            ["anchor"] = wordTip is null ? null : TestRect(wordTip.Anchor),
            ["bounds"] = wordTip is null ? null : TestRect(wordTip.Bounds),
        },
    };

    private FrameworkElement CorrectionTools()
    {
        var edit = EditLink();
        if (RecognizeAgain is null) return edit;
        return Ui.Wrap(6, edit, Ui.Link("重新识别", async () =>
        {
            ManuallyEdited = false;
            await RecognizeAgain();
        }));
    }

    // 先给出整句含义，再看原文和重点。每次只展开当前表达的说明，原图保留在卡片顶栏。
    private void RenderReading()
    {
        if (askVisible) { RenderQuestions(); return; }
        var items = expressions.OfType<JsonObject>().Where(item => item["text"]?.ToString() is { Length: > 0 })
            .DistinctBy(item => item["text"]!.ToString(), StringComparer.OrdinalIgnoreCase)
            .OrderBy(item => text.IndexOf(item["text"]!.ToString(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (!IsMultiGroup && translation.Length > 0)
        {
            var main = Ui.Text(translation, 18, FontWeights.SemiBold);
            main.IsTextSelectionEnabled = true;
            main.LineHeight = 28;
            Body.Children.Add(Ui.Stack(4, SectionLabel("译文"), main));
        }
        else if (!IsMultiGroup && translating)
            Body.Children.Add(Ui.Stack(6, SectionLabel("正在翻译"), LearningViews.Skeleton(2)));

        var actions = Ui.Row(5);
        if (items.Count > 0) actions.Children.Add(Ui.Link(annotate ? "关闭旁注" : "显示旁注", () => { annotate = !annotate; Render(); }));
        actions.Children.Add(LearningViews.SpeakButton(text, Language));
        actions.Children.Add(Ui.IconButton("\uE70F", "修改文字", BeginCorrection, 14));
        if (RecognizeAgain is not null)
            actions.Children.Add(Ui.IconButton("\uE72C", "重新识别", async () => { ManuallyEdited = false; await RecognizeAgain(); }, 14));
        if (local is { } definition)
        {
            Body.Children.Add(Ui.WithAction(WordLine([], size: 23), actions));
            if (definition.Phonetic.Length > 0) Body.Children.Add(Ui.Caption($"/{definition.Phonetic}/   ·   离线词典"));
            var gloss = Ui.Text(definition.Meaning, 16);
            gloss.IsTextSelectionEnabled = true;
            Body.Children.Add(gloss);
        }
        else
        {
            if (Body.Children.Count > 0) Body.Children.Add(new Border { Height = 1, Background = Ui.CardStroke });
            var header = Ui.WithAction(SectionLabel(OnlyCode ? "原文" : IsMultiGroup ? "段落 · 点词查义" : "原文 · 点词查义"), actions);
            if (HasStructuredLayout)
            {
                Body.Children.Add(header);
                RenderBlocks();
            }
            else
            {
                var marks = items.Select(item => new Mark(item["text"]!.ToString(), item["meaning"]?.ToString() ?? "",
                    saved.Contains(item["text"]!.ToString()) ? "saved" : "new"));
                var sentence = WordLine(marks, notes: annotate);
                Body.Children.Add(Ui.Stack(3, header, sentence));
            }
        }
        if (error.Length > 0)
        {
            var retry = needsSetup ? Ui.Button("翻译设置", null, () => App.Shell?.Open("settings", "model")) :
                Ui.Button("重试", null, () => _ = Translate());
            Body.Children.Add(Ui.WithAction(Ui.Text(error, 13, null, Ui.Critical), retry));
        }
        if (!online && !OnlyCode && local is null) Body.Children.Add(OfflineNote());
        if (explaining) Body.Children.Add(Ui.Caption("正在整理重点表达…"));
        if (items.Count > 0)
        {
            Body.Children.Add(new Border { Height = 1, Background = Ui.CardStroke });
            var label = Ui.Strong($"重点表达  {items.Count}", 15);
            Body.Children.Add(items.Count > 3 ? Ui.WithAction(label, Ui.Link(showAll ? "收起" : $"查看全部 {items.Count} 个", () =>
            {
                showAll = !showAll;
                if (!showAll) expanded = "";
                Render();
            })) : label);
            var terms = Ui.Stack(0);
            foreach (var item in items.Take(showAll ? items.Count : 3)) terms.Children.Add(ExpressionRow(item));
            Body.Children.Add(terms);
        }
        if (Neighbors?.Invoke() is { } nearby) Body.Children.Add(nearby);
        if (online && !OnlyCode && !needsSetup && text.Length is > 0 and <= 1500 && local is null)
        {
            var current = textVersion;
            analysis ??= LearningViews.Analysis(text, () => current == textVersion);
            Body.Children.Add(analysis);
        }
    }

    private static TextBlock SectionLabel(string text) => Ui.Text(text, 12, FontWeights.SemiBold, Ui.Accent);

    private void ToggleExpression(string phrase)
    {
        CloseWord();
        expanded = string.Equals(expanded, phrase, StringComparison.OrdinalIgnoreCase) ? "" : phrase;
        if (expanded.Length > 0) showAll = true;
        Render();
    }

    private FrameworkElement ExpressionRow(JsonObject item)
    {
        var phrase = item["text"]!.ToString();
        var meaning = item["meaning"]?.ToString() ?? "";
        var part = item["partOfSpeech"]?.ToString() ?? "未分类";
        var current = expanded.Equals(phrase, StringComparison.OrdinalIgnoreCase);
        var done = saved.Contains(phrase);
        var label = Ui.Text(phrase, 14.5, FontWeights.SemiBold, current ? Ui.Accent : null);
        var brief = Regex.Split(meaning, @"[；;，,。：:\r\n]")[0].Trim(' ', '“', '”', '"');
        var caption = Ui.Text(brief, 13, null, Ui.Secondary, false);
        var content = new Grid { ColumnSpacing = 8 };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(caption, 1);
        label.VerticalAlignment = caption.VerticalAlignment = VerticalAlignment.Center;
        content.Children.Add(label); content.Children.Add(caption);
        var more = new Button
        {
            Content = content, Padding = new Thickness(4, 7, 4, 7), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        Ui.AutomationName(more, (current ? "收起表达 " : "展开表达 ") + phrase);
        more.Click += (_, _) => ToggleExpression(phrase);
        var add = Ui.IconButton(done ? "\uE735" : "\uE734", (done ? "已收藏 " : "收藏 ") + phrase, () => { }, 15);
        if (done) add.Content = Ui.Icon("\uE735", 15, Ui.Accent);
        add.IsEnabled = !done && !saving.Contains((textVersion, phrase));
        add.Click += async (_, _) =>
        {
            add.IsEnabled = false;
            await Save(phrase, meaning, item["kind"]?.ToString() == "word" ? "word" : "phrase", part);
        };
        var row = Ui.WithAction(more, Ui.Row(2, LearningViews.SpeakButton(phrase, Language), add), 6);
        var panel = Ui.Stack(5, row);
        if (current)
        {
            var detail = Ui.Stack(6, Ui.Caption(part), Ui.Text(meaning, 14));
            if (item["reason"]?.ToString() is { Length: > 0 } reason) detail.Children.Add(Ui.Body2(reason));
            HyperlinkButton Knowledge(string title, string kind) => Ui.Link(title, async () =>
            {
                var version = textVersion;
                var reply = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_KNOWLEDGE_SET", ["text"] = phrase, ["knowledge"] = kind });
                if (version != textVersion) return;
                notice = (bool?)reply["ok"] == true ? $"已标记为「{title}」" : "标记失败，请重试";
                Render();
            });
            detail.Children.Add(Ui.Wrap(8, Ui.Link("查词", () => ShowWord(phrase)), Knowledge("认识", "known"), Knowledge("不认识", "unknown"),
                AskCard.AskLink("问这个词", () => AskCard.OpenFrom(Body, phrase, AskCard.SentenceAround(text, phrase), Source, Language))));
            panel.Children.Add(detail);
            panel.Padding = new Thickness(8, 0, 8, 10);
            panel.Background = Ui.Subtle;
            panel.CornerRadius = new CornerRadius(8);
            panel.DispatcherQueue.TryEnqueue(() => { if (panel.IsLoaded) panel.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = Motion.Enabled }); });
        }
        return panel;
    }
}
