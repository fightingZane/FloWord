using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace FlowWord.UI.Pages;

// 默认翻卡，语境选择复用已有的本机出题引擎。揭晓与评分分开，只有评分成功才推进本轮。
internal sealed partial class ReviewPage : AppPage
{
    private static readonly (string Title, string Grade)[] Grades = [("重来", "again"), ("困难", "hard"), ("良好", "good"), ("简单", "easy")];
    private readonly StackPanel stage = Ui.Stack(14);
    private readonly ProgressBar progress = new() { Maximum = 1, Value = 0 };
    private readonly TextBlock counter = Ui.Body2("");
    private readonly ToggleButton choices = new() { Content = "语境选择" };
    private readonly ToggleButton fill = new() { Content = "句中填空" };
    private readonly ScrollViewer scroll;
    internal sealed record PracticeTarget(string? Id = null, string[]? Ids = null);
    private readonly List<JsonObject> cards = new();
    private readonly List<JsonObject> missed = new();
    private bool practice;
    private SentenceView? inspection;
    private readonly int[] totals = new int[4];
    private int index, generation, exampleIndex;
    private string typed = "";
    private int? picked;
    private bool revealed, busy;
    private string feedback = "";
    private JsonArray Examples => cards[index]["examples"]!.AsArray();
    private JsonObject? Example => exampleIndex < Examples.Count ? Examples[exampleIndex] as JsonObject : null;
    private bool Filling => fill.IsChecked == true && Example is not null;
    private string[] Answers => Example?["answers"] is JsonArray answers
        ? answers.Select(value => value!.ToString()).ToArray() : Array.Empty<string>();
    private static string Canonical(string value) =>
        System.Text.RegularExpressions.Regex.Replace(value.Normalize(System.Text.NormalizationForm.FormKC).Replace('’', '\'').Trim(), @"\s+", " ");
    private bool FilledCorrectly => Answers.Any(answer => string.Equals(Canonical(typed), Canonical(answer), StringComparison.OrdinalIgnoreCase));
    private int Recommended => StudyPolicy.SuggestedGrade(
        HasOptions && picked != CorrectIndex || Filling && !FilledCorrectly || Dictating && !dictationCorrect, Dictating && usedHint);
    private JsonObject? Quiz => index < cards.Count ? cards[index]["quiz"] as JsonObject : null;
    private int? CorrectIndex => (int?)Quiz?["correctIndex"];
    private bool HasOptions => choices.IsChecked == true &&
        Quiz?["options"] is JsonArray { Count: 4 } && CorrectIndex is >= 0 and < 4 &&
        (Example is null ? Quiz["type"]?.ToString() == "meaning" :
            Quiz["contextId"] is null || Quiz["contextId"]?.ToString() == Example["id"]?.ToString());

    public ReviewPage()
    {
        Ui.AutomationName(choices, "语境选择");
        ToolTipService.SetToolTip(choices, "用已收藏的原句和本机词典出题。没有合适选项时仍然翻卡。");
        Ui.AutomationName(fill, "句中填空");
        ToolTipService.SetToolTip(fill, "遮住原句里的目标词，自己填写后核对。再点一次返回原句回想。");
        Ui.AutomationName(listen, "原句听写");
        ToolTipService.SetToolTip(listen, "用本机语音朗读完整原句，听写后可以逐词核对。");
        SetMode(App.Settings.Text("native.practiceMode"));
        foreach (var mode in new[] { fill, choices, listen })
        {
            mode.Click += (_, _) =>
            {
                if (busy || revealed) return;
                foreach (var other in new[] { fill, choices, listen }) if (mode != other) other.IsChecked = false;
                if (mode == choices) exampleIndex = 0;
                _ = RememberMode();
                ResetAnswer();
                Show();
            };
        }
        var header = Ui.WithAction(Ui.Title("复习"), Ui.Row(6, fill, choices, listen));
        undoLink = Ui.Link("撤销上条  Ctrl+Z", () => _ = UndoLast());
        undoLink.Visibility = Visibility.Collapsed;
        Ui.AutomationName(undoLink, "撤销上条");
        ToolTipService.SetToolTip(undoLink, "撤销上次评分或掌握标记 · Ctrl + Z");
        scroll = Ui.PageScroll(Ui.Stack(18, header, Ui.Stack(8, Ui.WithAction(counter, undoLink), progress), stage), 760);
        Content = scroll;
        IsTabStop = true;
        KeyDown += OnKey;
        Unloaded += (_, _) => { StopReading(); EndInspection(); };
    }

    private async Task Start(PracticeTarget? target = null)
    {
        StopReading();
        EndInspection();
        resumeError = false;
        stage.IsHitTestVisible = true;
        lastChange = null;
        pendingAnswer = null;
        mastered = 0;
        undoLink.Visibility = Visibility.Collapsed;
        missed.Clear();
        checkedAttempts = 0;
        practice = target is not null;
        var current = ++generation;
        index = exampleIndex = 0; ResetAnswer(); busy = true; feedback = "";
        Array.Clear(totals);
        cards.Clear();
        listen.IsEnabled = fill.IsEnabled = choices.IsEnabled = false;
        counter.Text = "正在准备本轮词句…";
        progress.Value = 0;
        stage.Children.Clear();
        stage.Children.Add(LearningViews.Skeleton(3));
        var request = new JsonObject
        {
            ["type"] = "DESKTOP_REVIEW_CARDS", ["practiceId"] = target?.Id,
            ["recent"] = target is { Id: null, Ids: null },
        };
        if (target?.Ids is { } ids) request["practiceIds"] = new JsonArray(ids.Select(id => (JsonNode)JsonValue.Create(id)!).ToArray());
        var result = await App.Engine.Send(request);
        if (current != generation) return;
        busy = false;
        if (result["ok"]?.GetValue<bool>() != true || result["cards"] is not JsonArray due)
        {
            counter.Text = "本轮还没有开始";
            stage.Children.Clear();
            stage.Children.Add(Ui.Card(Ui.Stack(12, Ui.Subtitle("无法读取复习计划"),
                Ui.Body2(result["error"]?.ToString() ?? "请稍后重试。"),
                Ui.Button("重新加载", "\uE72C", () => _ = Start(target), accent: true)), 24));
            return;
        }
        cards.AddRange(due.OfType<JsonObject>().Where(card => card["entry"]?["id"] is not null));
        Show();
    }

    private void EndInspection()
    {
        inspection?.Cancel();
        inspection = null;
    }

    private TextBlock RevealedLine(string sentence, string answer, string language, double size, JsonArray? highlights = null)
    {
        inspection = new SentenceView { Tag = "复习点词", Source = new DesktopLearningSource("FloWord", "复习原句", "selection") };
        var entry = cards[index]["entry"]!;
        var reviewed = !practice && entry["kind"]?.ToString() == "word" ? entry["text"]?.ToString() : null;
        return inspection.ReviewLine(sentence, answer, language, size, highlights, reviewed);
    }

    private void Show()
    {
        EndInspection();
        StopReading();
        answerField = null;
        counter.Foreground = Ui.Secondary;
        scroll.ChangeView(null, 0, null, true);
        stage.Children.Clear();
        progress.Maximum = Math.Max(1, cards.Count);
        progress.Value = index;
        undoLink.Visibility = lastChange is not null && !practice ? Visibility.Visible : Visibility.Collapsed;
        undoLink.IsEnabled = !busy;
        listen.Visibility = choices.Visibility = fill.Visibility = index < cards.Count ? Visibility.Visible : Visibility.Collapsed;
        choices.IsEnabled = !busy && !revealed && index < cards.Count;
        fill.IsEnabled = choices.IsEnabled && (Example is not null || fill.IsChecked == true);
        listen.IsEnabled = choices.IsEnabled && (CanDictate || listen.IsChecked == true);
        if (cards.Count == 0)
        {
            counter.Text = "当前没有到期的词句";
            stage.Children.Add(Ui.FeatureCard(Ui.Stack(14, Ui.Icon("\uE73E", 28, Ui.Accent), Ui.Subtitle("今天的复习已完成"),
                Ui.Body2("可以自由练习最近的收藏。词本为空时会用三句示例，不写入复习记录。"),
                Ui.Wrap(8, Ui.Button("自由练习", "\uE768", () => _ = Start(new PracticeTarget()), accent: true),
                    Ui.Button("去查词", "\uE721", () => App.Shell?.Open("lookup")),
                    Ui.Button("打开单词本", "\uE8F1", () => App.Shell?.Open("wordbook")), Ui.Button("回首页", "\uE80F", () => App.Shell?.Open("home"))))));
            return;
        }
        if (index >= cards.Count) { Summary(); if (IsLoaded && !MainWindow.NoActivateTest) Focus(FocusState.Programmatic); return; }
        counter.Text = practice ? $"自由练习  {index + 1} / {cards.Count}    ·    不改变复习计划" : $"第 {index + 1} / {cards.Count} 条    ·    已完成 {index} 条";
        if (cards[index]["demo"]?.GetValue<bool>() == true) counter.Text = $"示例练习  {index + 1} / {cards.Count}    ·    不写入单词本和复习记录";
        RenderCard(cards[index]["entry"]!.AsObject());
        if (feedback.Length > 0) stage.Children.Add(Ui.Caption(feedback));
        if (answerField is null) DispatcherQueue.TryEnqueue(() => { if (IsLoaded && answerField is null && !MainWindow.NoActivateTest) Focus(FocusState.Programmatic); });
    }

    private void RenderCard(JsonObject entry)
    {
        var text = entry["text"]!.ToString();
        var language = LearningLanguages.EntryLanguage(entry);
        var sentence = entry["kind"]?.ToString() == "sentence";
        if (Dictating && !revealed)
        {
            ListeningQuestion(language);
            return;
        }
        var example = Example;
        var dictation = Dictating && revealed ? Dictation.Compare(ListeningText, typed) : null;
        var mask = !revealed && (Filling || HasOptions && Quiz?["type"]?.ToString() == "cloze");
        var question = revealed ? "核对答案" : mask ? "原句中缺了哪个词？" :
            example is not null ? "高亮的部分在这里是什么意思？" : sentence ? "回想整句的意思" : "回想词义";
        var face = Ui.Stack(14, Ui.Text(question, 14, FontWeights.SemiBold, Ui.Accent));
        if (example is not null)
        {
            var original = example["sentence"]!.ToString();
            var line = revealed ? RevealedLine(original, example["translation"]?.ToString() ?? "", language,
                original.Length > 100 ? 20 : 24, example["ranges"] as JsonArray) : ContextLine(example, mask);
            MarkMissed(line, dictation);
            face.Children.Add(Ui.WithAction(line, ReadingButton(original, language)));
            var title = example["title"]?.ToString() ?? "收藏原句";
            if (mask && Answers.Any(answer => title.Contains(answer, StringComparison.OrdinalIgnoreCase))) title = "收藏原句";
            var label = Ui.Text(title, 13, null, Ui.Secondary, false);
            if (Examples.Count > 1 && !revealed && choices.IsChecked != true)
                face.Children.Add(Ui.WithAction(label, Ui.Link($"换一句  {exampleIndex + 1} / {Examples.Count}", NextExample)));
            else face.Children.Add(label);
        }
        else
        {
            var line = revealed && sentence ? RevealedLine(text, entry["translation"]?.ToString() ?? "", language, 22)
                : Ui.Text(text, text.Length > 48 ? 22 : 29, FontWeights.SemiBold);
            MarkMissed(line, dictation);
            face.Children.Add(Ui.WithAction(line, ReadingButton(text, language)));
            if (!sentence && !revealed)
                face.Children.Add(Ui.WithAction(Ui.Body2("还没有合适的原句。"), Ui.Link("补充例句", () => _ = AddExample(entry))));
        }
        if (revealed && inspection is not null) face.Children.Add(Ui.Caption("点原句里的单词查义，点星带句收藏"));
        if (revealed) RenderAnswer(face, entry, language, text, dictation);
        stage.Children.Add(Ui.FeatureCard(face, 24));
        if (revealed && practice)
        {
            var next = Ui.Button(index + 1 == cards.Count ? "完成练习" : "下一条", "\uE76C", () => Advance(), accent: true);
            next.HorizontalAlignment = HorizontalAlignment.Stretch;
            next.MinHeight = 42;
            var retry = Ui.Button("再试这条", "\uE72C", TryAgain);
            retry.MinHeight = 42;
            stage.Children.Add(Ui.WithAction(next, retry));
        }
        else if (revealed) GradeActions();
        else if (Filling) FillActions();
        else if (HasOptions) QuestionActions();
        else
        {
            var reveal = Ui.Button("显示答案（空格）", "\uE7B3", () => Reveal(), accent: true);
            reveal.MinHeight = 44;
            reveal.HorizontalAlignment = HorizontalAlignment.Stretch;
            stage.Children.Add(reveal);
            if (choices.IsChecked == true && example is not null) stage.Children.Add(Ui.Caption("这条内容没有足够的干扰项，先试着自己回想。"));
        }
    }

    private static void MarkMissed(TextBlock line, Dictation.Result? dictation)
    {
        if (dictation is not { Missing.Count: > 0 } || new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast) return;
        var marker = new TextHighlighter { Foreground = Ui.Critical, Background = Ui.Subtle };
        foreach (var word in dictation.Missing)
            marker.Ranges.Add(new TextRange { StartIndex = word.Index, Length = word.Length });
        line.TextHighlighters.Add(marker);
    }

    private void RenderAnswer(StackPanel face, JsonObject entry, string language, string text, Dictation.Result? dictation)
    {
        face.Children.Add(new Border { Height = 1, Background = Ui.CardStroke });
        if (dictation is not null) RenderDictationResult(face, dictation, language);
        if (picked is { } choice)
        {
            var right = choice == CorrectIndex;
            face.Children.Add(Ui.Text(right ? "答对了" : $"选了「{Quiz?["options"]?[choice]}」，正确答案是「{Quiz?["answer"]}」", 15,
                FontWeights.SemiBold, right ? Ui.Accent : Ui.Critical));
        }
        if (Filling)
        {
            var correct = string.Join(" / ", Answers);
            var message = typed.Length == 0 ? $"原句用词  {correct}" : FilledCorrectly ? "填对了" : $"你的答案  {typed}    ·    原句用词  {correct}";
            face.Children.Add(Ui.Text(message, 15, FontWeights.SemiBold, FilledCorrectly || typed.Length == 0 ? Ui.Accent : Ui.Critical));
        }
        var primary = entry["translation"]?.ToString()?.Trim() ?? "";
        var inContext = Example?["meaning"]?.ToString()?.Trim() ?? "";
        var translation = Example?["translation"]?.ToString()?.Trim() ?? "";
        var meaning = inContext.Length > 0 ? inContext : primary;
        if (Example is not null)
            face.Children.Add(Ui.WithAction(Ui.Strong(text, 20), LearningViews.SpeakButton(text, language)));
        if (meaning.Length == 0 && entry["kind"]?.ToString() != "sentence" && WordLookup.Local(text, language) is { } local)
        {
            meaning = local.FirstSense;
            face.Children.Add(Ui.Caption("来自本机词典，原词条未改动"));
        }
        if (meaning.Length > 0)
        {
            if (Example is not null && inContext.Length == 0)
                face.Children.Add(Ui.Caption("词本参考义，尚未设置本句词义"));
            face.Children.Add(Ui.Text(meaning, 18, FontWeights.SemiBold));
            if (primary.Length > 0 && inContext.Length > 0 && primary != inContext)
                face.Children.Add(Ui.Body2($"词本释义    {primary}"));
        }
        else face.Children.Add(Ui.Body2("这条收藏还没有释义，可以先在单词本补充。"));
        if (translation.Length > 0 && translation != meaning && translation != primary) face.Children.Add(Ui.Body2(translation));
        if (cards[index]["demo"]?.GetValue<bool>() == true) return;
        var target = new WordbookPage.EntryTarget(entry["id"]!.ToString(), text, language);
        var open = Ui.Link(primary.Length == 0 ? "补充释义" : "查看词条和来源", () => App.Shell?.Open("wordbook", target));
        if (entry["kind"]?.ToString() == "sentence") { face.Children.Add(open); return; }
        var links = Ui.Wrap(12, open, Ui.Link("补充例句", () => _ = AddExample(entry)));
        if (Example is { } example && example["occurrenceId"]?.ToString() is { Length: > 0 } id)
        {
            var edit = Ui.Link("改本句词义", async () =>
            {
                var current = generation;
                var updated = await ExampleEditor.EditMeaning(XamlRoot, id, example["sentence"]!.ToString(), inContext);
                if (current != generation || updated is null) return;
                example["meaning"] = updated;
                Show();
            });
            edit.Margin = new Thickness(0, 0, 12, 0);
            links.Children.Add(edit);
        }
        else if (Example is { } suggestion)
        {
            links.Children.Add(Ui.Link("关联这句并补词义", () => _ = AddExample(entry, suggestion)));
        }
        face.Children.Add(links);
    }

    private static TextBlock ContextLine(JsonObject example, bool mask)
    {
        var sentence = example["sentence"]!.ToString();
        var line = Ui.Text("", sentence.Length > 100 ? 20 : 24);
        if (mask)
        {
            line.Text = example["masked"]!.ToString();
            return line;
        }
        var offset = 0;
        foreach (var part in example["ranges"]!.AsArray().OfType<JsonObject>())
        {
            var start = (int)part["start"]!;
            var end = (int)part["end"]!;
            if (start < offset || end <= start || end > sentence.Length) continue;
            line.Inlines.Add(new Run { Text = sentence[offset..start] });
            line.Inlines.Add(new Run { Text = sentence[start..end], Foreground = Ui.Accent, FontWeight = FontWeights.Bold });
            offset = end;
        }
        line.Inlines.Add(new Run { Text = sentence[offset..] });
        Ui.AutomationName(line, sentence);
        return line;
    }

    private void NextExample()
    {
        if (busy || revealed || Examples.Count < 2) return;
        exampleIndex = (exampleIndex + 1) % Examples.Count;
        ResetAnswer();
        Show();
    }

    private async Task AddExample(JsonObject entry, JsonObject? suggested = null)
    {
        if (busy) return;
        var current = generation;
        busy = true;
        try
        {
            // 再练错题时卡片原先的版本早于刚保存的评分。补句前读取完整的新词条，保留最新排期与个人修改。
            var id = entry["id"]!.ToString();
            var snapshot = await App.Engine.Send(new JsonObject { ["type"] = "DESKTOP_BOOK_ENTRY", ["id"] = id });
            if (current != generation || index >= cards.Count || !ReferenceEquals(cards[index]["entry"], entry)) return;
            if (snapshot["ok"]?.GetValue<bool>() != true || snapshot["entry"] is not JsonObject latest)
            {
                App.Shell?.Notice(snapshot["error"]?.ToString() ?? "这条收藏已不存在，请返回单词本查看。", true);
                return;
            }
            var fresh = (JsonObject)latest.DeepClone();
            cards[index]["entry"] = fresh;
            var added = await ExampleEditor.Add(XamlRoot, fresh, suggested);
            if (current != generation || added is null) return;
            var duplicate = Examples.OfType<JsonObject>().FirstOrDefault(item => item["sentence"]?.ToString() == added["sentence"]?.ToString());
            if (duplicate is not null) Examples.Remove(duplicate);
            Examples.Insert(0, added);
            exampleIndex = 0;
            ResetAnswer();
            choices.IsChecked = false;
            feedback = "例句已存入单词本，复习进度不变。";
        }
        finally
        {
            if (current == generation) { busy = false; Show(); }
        }
    }

    private void FillActions()
    {
        var hint = Answers.Length > 1 ? "填写任意一处的原词形，回车核对" : "填写原句中的词或短语，回车核对";
        var input = new TextBox { PlaceholderText = hint, FontSize = 16, MinHeight = 40, MaxLength = 150, IsSpellCheckEnabled = false, IsTextPredictionEnabled = false };
        Ui.AutomationName(input, "句中填空答案");
        BindAnswer(input);
        input.KeyDown += (_, args) =>
        {
            if (args.Key != VirtualKey.Enter) return;
            args.Handled = true;
            if (!args.KeyStatus.WasKeyDown) { typed = input.Text.Trim(); Reveal(); }
        };
        var submit = Ui.Button("核对答案", null, () => { typed = input.Text.Trim(); Reveal(); }, accent: true);
        submit.MinHeight = 40;
        stage.Children.Add(Ui.WithAction(input, submit));
        stage.Children.Add(Ui.Link("想不起来，查看答案", () => { typed = ""; Reveal(); }));
    }

    private void QuestionActions()
    {
        var layout = new Grid { RowSpacing = 8, ColumnSpacing = 8 };
        for (var i = 0; i < 2; i++)
        {
            layout.ColumnDefinitions.Add(new ColumnDefinition());
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        for (var i = 0; i < 4; i++)
        {
            var choice = i;
            var answer = Quiz!["options"]![i]!.ToString();
            var pick = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                MinHeight = 48, Padding = new Thickness(14, 10, 14, 10),
                Content = Ui.WithAction(Ui.Text(answer, 16), Ui.KeyBadge((i + 1).ToString())),
            };
            Ui.AutomationName(pick, $"选项 {i + 1} {answer}");
            pick.Click += (_, _) => Reveal(choice);
            Grid.SetRow(pick, i / 2); Grid.SetColumn(pick, i % 2);
            layout.Children.Add(pick);
        }
        stage.Children.Add(layout);
        stage.Children.Add(Ui.Link("想不起来，查看答案（空格）", () => Reveal()));
    }

    private void GradeActions()
    {
        var grades = new Grid { ColumnSpacing = 8 };
        for (var i = 0; i < Grades.Length; i++)
        {
            var number = i;
            grades.ColumnDefinitions.Add(new ColumnDefinition());
            var button = Ui.Button(Grades[i].Title, null, () => _ = Rate(number), accent: i == Recommended);
            var interval = Interval(i);
            button.Content = Ui.Stack(2, Ui.Strong(Grades[i].Title, 15), Ui.Text(interval, 12));
            ToolTipService.SetToolTip(button, $"按 {i + 1} · 预计 {interval}后再见");
            ((StackPanel)button.Content).Children.OfType<TextBlock>().Last().HorizontalAlignment = HorizontalAlignment.Center;
            Ui.AutomationName(button, $"{Grades[i].Title}（{i + 1}）");
            button.MinHeight = 56; button.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(button, i); grades.Children.Add(button);
        }
        stage.Children.Add(grades);
        var known = Ui.Link("已掌握  M", () => _ = Rate(-1));
        Ui.AutomationName(known, "已掌握");
        ToolTipService.SetToolTip(known, "不再加入到期复习 · M，可撤销");
        stage.Children.Add(Ui.WithAction(Ui.Body2($"按 1–4 评分，空格选「{Grades[Recommended].Title}」。下次间隔为预估。"), known));
    }

    private void Summary()
    {
        counter.Text = $"已完成 {cards.Count} / {cards.Count} 条";
        if (practice) { PracticeSummary(); return; }
        var counts = new Grid { ColumnSpacing = 8 };
        for (var i = 0; i < Grades.Length; i++)
        {
            counts.ColumnDefinitions.Add(new ColumnDefinition());
            var item = Ui.Card(Ui.Stack(4, Ui.Caption(Grades[i].Title), Ui.Strong(totals[i].ToString(), 24)), 12);
            Grid.SetColumn(item, i);
            counts.Children.Add(item);
        }
        var remaining = Ui.Body2("正在读取剩余数量…");
        _ = Remaining(remaining);
        stage.Children.Add(Ui.FeatureCard(Ui.Stack(18, Ui.Row(10, Ui.Icon("\uE73E", 26, Ui.Accent), Ui.Subtitle($"本轮完成 {index} 条")), counts, remaining,
            Ui.Body2("本轮记录已保存，已掌握的词条将不再排入到期复习。"),
            Ui.Wrap(8, Ui.Button("再来一轮", "\uE72C", () => _ = Start(), accent: true), Ui.Button("单词本", "\uE8F1", () => App.Shell?.Open("wordbook")),
                Ui.Button("回首页", "\uE80F", () => App.Shell?.Open("home"))))));
        OfferMistakes();
        Motion.Enter(stage.Children.Cast<UIElement>());
    }

    private void Reveal(int? choice = null)
    {
        if (revealed || busy || index >= cards.Count) return;
        picked = choice;
        revealed = true;
        Show();
    }

    private async Task Rate(int number)
    {
        if (!revealed || busy || index >= cards.Count || practice) return;
        busy = true;
        var current = generation;
        var id = cards[index]["entry"]!["id"]!.ToString();
        var grade = number < 0 ? (Title: "已掌握", Grade: "mastered") : Grades[number];
        counter.Text = number < 0 ? "正在标记为已掌握…" : "正在保存评分…";
        undoLink.IsEnabled = false;
        var result = await App.Engine.Send(new JsonObject { ["type"] = "DESKTOP_REVIEW_CHANGE", ["id"] = id,
            ["version"] = cards[index]["entry"]!["updatedAt"]!.DeepClone(), ["action"] = grade.Grade });
        if (current != generation) return;
        busy = false;
        if (result["ok"]?.GetValue<bool>() != true)
        {
            Show();
            App.Shell?.Notice(result["error"]?.ToString() ?? "评分没有保存，请重试。", true, "重新加载", () => _ = Start());
            return;
        }
        lastChange = new ReviewAction(index, id, (long)result["version"]!, number, missed.Count, exampleIndex, typed, picked, usedHint, Mode);
        if (number < 0) mastered++;
        else
        {
            if (number < 2 || Recommended == 0) MarkForPractice(alternate: true);
            totals[number]++;
        }
        feedback = $"上一条已记为「{grade.Title}」";
        if (number >= 0 && (long?)result["review"]?["dueAt"] is { } next)
            feedback += $"    ·    下次复习 {DateTimeOffset.FromUnixTimeMilliseconds(next).LocalDateTime:M 月 d 日 HH:mm}";
        Advance();
    }

    private void TryAgain()
    {
        if (!practice || !revealed || busy || index >= cards.Count) return;
        // 留在同一句和同一种练习模式。隐藏上一次的输入、提示与答案，不产生评分。
        ResetAnswer();
        feedback = "";
        Show();
    }

    private void Advance()
    {
        if (!revealed || busy || index >= cards.Count) return;
        if (practice && (HasOptions || Filling || Dictating))
        {
            checkedAttempts++;
            if (Recommended == 0) MarkForPractice(alternate: false);
        }
        index++;
        exampleIndex = 0;
        ResetAnswer();
        if (!practice && pendingAnswer is { } answer && index < cards.Count && Id(cards[index]) == answer.Id)
        {
            SetMode(answer.Mode);
            exampleIndex = Math.Max(0, Examples.ToList().FindIndex(x => x?["sentence"]?.ToString() == answer.Sentence));
            if (Example?["sentence"]?.ToString() == answer.Sentence)
            {
                typed = answer.Text;
                usedHint = answer.Hint;
                revealed = answer.Revealed;
                picked = answer.Picked;
            }
        }
        pendingAnswer = null;
        Show();
    }

    private async void OnKey(object sender, KeyRoutedEventArgs args)
    {
        if (inspection?.Inspecting == true || args.OriginalSource is Hyperlink) return;
        if (!args.Handled && args.OriginalSource is not TextBox && FocusManager.GetFocusedElement(XamlRoot) is not TextBox &&
            !busy && !practice && !args.KeyStatus.WasKeyDown && !resumeError)
        {
            var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            var alt = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            var shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            if (ctrl && !alt && !shift && args.Key == VirtualKey.Z && lastChange is not null)
            { args.Handled = true; await UndoLast(); return; }
            if (!ctrl && !alt && !shift && args.Key == VirtualKey.M && revealed)
            { args.Handled = true; await Rate(-1); return; }
        }
        if (args.Handled || args.OriginalSource is TextBox || FocusManager.GetFocusedElement(XamlRoot) is TextBox || !IsReviewKey(args.Key) || index >= cards.Count) return;
        if (args.OriginalSource is ButtonBase && args.Key is VirtualKey.Enter or VirtualKey.Space) return;
        if (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down)
            || Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down)) return;
        args.Handled = true;
        await HandleKey(args.Key, args.KeyStatus.WasKeyDown);
    }

    private static bool IsReviewKey(VirtualKey key) => key is VirtualKey.Space or VirtualKey.Enter
        or >= VirtualKey.Number1 and <= VirtualKey.Number4 or >= VirtualKey.NumberPad1 and <= VirtualKey.NumberPad4;

    internal async Task HandleKey(VirtualKey key, bool repeat)
    {
        if (repeat || busy || resumeError || index >= cards.Count || !IsReviewKey(key)) return;
        var confirm = key is VirtualKey.Space or VirtualKey.Enter;
        var number = (int)key - (int)(key >= VirtualKey.NumberPad1 ? VirtualKey.NumberPad1 : VirtualKey.Number1);
        if (revealed && practice) { if (confirm) Advance(); }
        else if (revealed) await Rate(confirm ? Recommended : number);
        else if (confirm) Reveal();
        else if (HasOptions) Reveal(number);
    }

    internal JsonObject TestState() => new() { ["ok"] = true, ["index"] = index, ["revealed"] = revealed, ["busy"] = busy, ["practice"] = practice, ["missed"] = missed.Count };
}
