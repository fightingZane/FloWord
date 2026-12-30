using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Windows.Foundation;

namespace FlowWord.UI;

internal sealed partial class SentenceView
{
    private sealed class WordPanel(WordInSentence hit, int start, string? unitId, string? phrase,
        WordLookup.Definition? definition, WordExplanation initial)
    {
        public readonly WordInSentence Hit = hit;
        public readonly int Start = start;
        public readonly string? UnitId = unitId, Phrase = phrase;
        public readonly WordLookup.Definition? Definition = definition;
        public WordExplanation Answer = initial;
        public CancellationTokenSource? Request;
        public bool Busy, ShowAll, FromModel, Bookmarked, Saving, Cached;
        public string Message = "";
    }

    private WordPanel? word;
    private WordTip? wordTip;
    private bool inReview;
    private string? reviewingWord;
    private FrameworkElement? reviewAnchor;
    private FrameworkElement WordHost => reviewAnchor ?? Body;
    internal bool Inspecting => word is not null;

    // 复习页只在揭晓后生成可点击的行。范围来自出题时的实际词位，保留同词多义的高亮。
    internal TextBlock ReviewLine(string original, string meaning, string code, double size, JsonArray? highlights, string? reviewed)
    {
        inReview = true;
        reviewingWord = reviewed;
        initialLanguage = code;
        text = original;
        translation = meaning;
        status = "ready";
        var line = (TextBlock)WordLine([], original, size, highlights: highlights);
        reviewAnchor = line;
        Ui.AutomationName(line, original);
        return line;
    }

    internal bool CloseWord()
    {
        if (word is not { } previous) return false;
        word = null;
        previous.Request?.Cancel();
        wordTip?.Dispose();
        wordTip = null;
        return true;
    }

    // 高亮的多词表达仍按单词命中。词组整义保留在原有的重点表达和旁注入口。
    private FrameworkElement WordLine(IEnumerable<Mark> marks, string? source = null, double? size = null,
        string? unitId = null, bool notes = false, JsonArray? highlights = null)
    {
        var original = source ?? text;
        var font = size ?? (translation.Length > 0 ? 15.5 : 17);
        var ranges = LearningViews.MarkRanges(original, marks);
        var tokens = WordInSentence.Split(original, Language);
        var normal = Ui.Res("TextFillColorPrimaryBrush");
        var accent = Ui.Accent;
        var cursor = 0;
        TextBlock Section(int from, int to)
        {
            var line = Ui.Text("", font);
            line.LineHeight = Math.Round(font * 1.55);
            Point? pressed = null;
            line.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler(
                (_, e) => pressed = e.GetCurrentPoint(line).Position), true);
            var position = from;
            while (cursor < tokens.Count && tokens[cursor].Start < to)
            {
                var token = tokens[cursor++];
                if (token.Start < position || token.End > to) continue;
                if (token.Start > position) line.Inlines.Add(new Run { Text = original[position..token.Start] });
                var raw = original[token.Start..token.End];
                var marked = ranges.FirstOrDefault(r => token.Start >= r.Start && token.End <= r.End).Mark;
                var highlight = marked is not null || highlights?.OfType<JsonObject>().Any(range =>
                    (int?)range["start"] <= token.Start && (int?)range["end"] >= token.End) == true;
                var selected = word is { } current && current.UnitId == unitId && current.Start == token.Start;
                var link = new Hyperlink
                {
                    Foreground = highlight ? accent : normal,
                    FontWeight = highlight ? FontWeights.SemiBold : FontWeights.Normal,
                    UnderlineStyle = selected ? UnderlineStyle.Single : UnderlineStyle.None,
                };
                Ui.AutomationName(link, "查词 " + raw);
                link.Inlines.Add(new Run { Text = raw });
                link.Click += (_, _) =>
                {
                    var point = pressed;
                    pressed = null;
                    _ = InspectWord(original, token, unitId, marked?.Text, line, link, point);
                };
                if (selected) wordTip?.Rebind(line, link);
                line.Inlines.Add(link);
                position = token.End;
            }
            if (position < to) line.Inlines.Add(new Run { Text = original[position..to] });
            return line;
        }
        if (!notes || ranges.Count == 0) return Section(0, original.Length);
        var panel = new WrapPanel { LineSpacing = 4 };
        var offset = 0;
        foreach (var (start, end, mark) in ranges)
        {
            if (start > offset) panel.Children.Add(Section(offset, start));
            var phrase = Section(start, end);
            var caption = Ui.Link(LearningViews.ShortGloss(mark.Meaning), () =>
            {
                if (HasPopupTools) ToggleExpression(mark.Text); else ShowWord(mark.Text, source);
            });
            caption.FontSize = 12;
            caption.MinHeight = 18;
            caption.Padding = new Thickness(1, 0, 1, 1);
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            ToolTipService.SetToolTip(caption, mark.Meaning);
            var group = Ui.Stack(0, phrase, caption);
            group.Margin = new Thickness(2, 0, 2, 0);
            panel.Children.Add(group);
            offset = end;
        }
        if (offset < original.Length) panel.Children.Add(Section(offset, original.Length));
        return panel;
    }

    private async Task InspectWord(string original, WordInSentence.Span token, string? unitId, string? expression,
        TextBlock line, Hyperlink link, Point? pressed)
    {
        var same = word is { } previous && previous.Start == token.Start && previous.UnitId == unitId;
        CloseWord();
        if (same || !line.IsLoaded || line.XamlRoot.Content is not Grid) return;
        if (!IsReady || editing || changing || detached) return;
        var hit = WordInSentence.Find(original, token, Language ?? LearningLanguages.Primary, unitId is null ? Context : "");
        var language = inReview ? hit.Language : PassageLanguage(hit.Sentence);
        hit = hit with { Language = language };
        var match = expressions.OfType<JsonObject>().FirstOrDefault(item =>
            expression is not null && item["text"]?.ToString().Equals(expression, StringComparison.OrdinalIgnoreCase) == true);
        var note = WordExplanation.Local(hit, expression ?? "", match?["meaning"]?.ToString() ?? "",
            match?["partOfSpeech"]?.ToString() ?? "", match?["reason"]?.ToString() ?? "", TranslationOf(hit, unitId));
        var current = word = new WordPanel(hit, token.Start, unitId, expression, WordLookup.Local(hit.Word, language), note);
        // 避免重复收藏当前考词，造成后续评分版本冲突。
        current.Bookmarked = reviewingWord is not null &&
            (reviewingWord.Equals(hit.Word, StringComparison.OrdinalIgnoreCase) ||
             reviewingWord.Equals(current.Definition?.Word, StringComparison.OrdinalIgnoreCase));
        current.Busy = AskPresets.AutoWord && App.Settings.Flag("flowword.onlineTranslation.v1");
        wordTip = new WordTip(line, link, pressed, () => { if (word == current && wordFlyout is null) CloseWord(); });
        RefreshWord(current);
        if (BeforeQuestion is not null) await BeforeQuestion();
        if (word == current && current.Busy && IsReady) await ExplainWord(current);
    }

    private string TranslationOf(WordInSentence hit, string? unitId)
    {
        var unit = unitId is null ? null : units.FirstOrDefault(row => row.Id == unitId);
        if (unit is not null && unit.Text.Trim() == hit.Sentence && blockTranslations.TryGetValue(unit.Id, out var zh)) return zh;
        return !IsMultiGroup && text.Trim() == hit.Sentence ? translation : "";
    }

    private async Task ExplainWord(WordPanel panel, bool fresh = false)
    {
        if (word != panel || panel.Request is not null) return;
        using var request = new CancellationTokenSource();
        panel.Request = request;
        var token = request.Token;
        if (!panel.Busy)
        {
            panel.Busy = true;
            panel.Message = "";
            RefreshWord(panel);
        }
        try
        {
            var hit = panel.Hit;
            if (hit.Word.Length > AskPresets.MaxTerm) { panel.Message = "这个词太长，建议使用整句问答。"; return; }
            var ready = await AskClient.Check();
            if (token.IsCancellationRequested || word != panel) return;
            if (!ready.Ready) { panel.Message = ready.Message; return; }
            var result = await AskClient.Ask(new AskRequest(hit.Word, hit.Sentence, hit.Question(), [], "brief", fresh,
                hit.Language), _ => { }, token);
            if (token.IsCancellationRequested || word != panel) return;
            if (!result.Ok) { panel.Message = result.Cancelled ? "本次解析已停止。" : result.Error; return; }
            var answer = WordExplanation.Parse(result.Answer);
            if (answer.Meaning.Length == 0 && answer.Role.Length == 0) { panel.Message = "没有得到这处用法，请重试。"; return; }
            panel.Answer = new(answer.Meaning.Length > 0 ? answer.Meaning : panel.Answer.Meaning,
                answer.Role.Length > 0 ? answer.Role : panel.Answer.Role, answer.General);
            panel.FromModel = true; panel.Cached = result.Cached;
        }
        catch (Exception) { if (!token.IsCancellationRequested) panel.Message = "暂时没能解析这句话。"; }
        finally
        {
            panel.Busy = false; panel.Request = null;
            if (word == panel) RefreshWord(panel);
        }
    }

    private async Task<bool> BookmarkWord(WordPanel panel)
    {
        if (word != panel || panel.Saving || panel.Busy) return false;
        if (panel.Bookmarked) return true;
        panel.Saving = true;
        try
        {
            var hit = panel.Hit;
            var meaning = panel.Answer.Meaning.Length > 0 ? panel.Answer.Meaning : panel.Definition?.FirstSense ?? panel.Answer.General;
            panel.Bookmarked = await Save(panel.Definition?.Word ?? hit.Word, meaning, "word", "未分类",
                hit.Sentence, TranslationOf(hit, panel.UnitId), hit.Language, includePicture: false, wordStart: hit.RepeatedPosition,
                wordMeaning: panel.Answer.Meaning);
            return panel.Bookmarked;
        }
        finally { panel.Saving = false; RefreshWord(panel); }
    }

    private void RefreshWord(WordPanel panel)
    {
        if (word != panel || wordTip is null) return;
        var hit = panel.Hit;
        var answer = panel.Answer;
        var def = panel.Definition;
        var heading = Ui.Stack(1, Ui.Strong(hit.Word, 17));
        var form = def is not null && !string.Equals(def.Word, hit.Word, StringComparison.OrdinalIgnoreCase) ? "原形 " + def.Word : "";
        var sound = def?.Phonetic is { Length: > 0 } ipa ? "/" + ipa + "/" : "";
        var meta = string.Join("   ", new[] { form, sound }.Where(value => value.Length > 0));
        if (meta.Length > 0) heading.Children.Add(Ui.Caption(meta));
        var spoken = LearningViews.SpeakButton(hit.Word, hit.Language);
        var close = Ui.IconButton("\uE711", "收起单词释义", () => CloseWord(), 14);
        var add = Ui.Button("", panel.Bookmarked ? "\uE735" : "\uE734");
        add.Padding = new Thickness(6);
        Ui.AutomationName(add, (panel.Bookmarked ? "已收藏单词 " : "收藏单词 ") + hit.Word);
        add.IsEnabled = !panel.Bookmarked && !panel.Saving && !panel.Busy;
        ToolTipService.SetToolTip(add, panel.Bookmarked ? "已在单词本" : "保存这个词和它所在的句子");
        add.Click += async (_, _) =>
        {
            if (word != panel || panel.Saving || panel.Busy || panel.Bookmarked) return;
            add.IsEnabled = false;
            await BookmarkWord(panel);
        };
        var body = Ui.Stack(5, Ui.WithAction(heading, Ui.Row(2, spoken, add, close)));
        if (answer.Meaning.Length > 0)
        {
            var meaning = Ui.Text(answer.Meaning, 17, FontWeights.SemiBold, Ui.Accent);
            meaning.IsTextSelectionEnabled = true;
            var source = Ui.Caption(panel.FromModel ? panel.Cached ? "本句 · 已缓存" : "本句 · AI" : "本句参考");
            if (panel.FromModel) ToolTipService.SetToolTip(source, "AI 解析仅使用这个词和它所在的句子");
            body.Children.Add(Ui.WithAction(meaning, source));
        }
        if (answer.Role.Length > 0)
        {
            var role = Ui.Text(answer.Role, 13, null, Ui.Secondary);
            role.IsTextSelectionEnabled = true;
            body.Children.Add(role);
        }
        var general = def?.Meaning ?? answer.General;
        if (general.Length > 0)
        {
            var hasMeaning = answer.Meaning.Length > 0;
            var gloss = Ui.Text(general, hasMeaning ? 13 : 15, null, hasMeaning ? Ui.Secondary : null);
            gloss.IsTextSelectionEnabled = true;
            var label = Ui.Caption(def is null ? "常见义" : "词典释义");
            var canExpand = general.Length > 19 || general.Contains('\n');
            if (canExpand && !panel.ShowAll)
            {
                gloss.MaxLines = hasMeaning ? 1 : 2;
                gloss.TextTrimming = TextTrimming.CharacterEllipsis;
            }
            var toggle = Ui.Link(panel.ShowAll ? "收起" : "展开", () => { panel.ShowAll = !panel.ShowAll; RefreshWord(panel); });
            toggle.FontSize = 12;
            Ui.AutomationName(toggle, panel.ShowAll ? "收起详细释义" : "展开释义");
            if (!hasMeaning || panel.ShowAll) body.Children.Add(canExpand ? Ui.WithAction(label, toggle) : label);
            body.Children.Add(hasMeaning && canExpand && !panel.ShowAll ? Ui.WithAction(gloss, toggle) : gloss);
        }
        else if (!panel.Busy) body.Children.Add(Ui.Caption("本机词典暂无这个词的释义。"));
        if (panel.Busy)
        {
            var stop = Ui.Link("停止", () =>
            {
                panel.Message = "已停止解析。";
                if (panel.Request is { } request) request.Cancel();
                else { panel.Busy = false; RefreshWord(panel); }
            });
            body.Children.Add(Ui.WithAction(Ui.Caption("正在结合原句分析…"), stop));
        }
        if (panel.Message.Length > 0) body.Children.Add(Ui.Body2(panel.Message));
        var actions = Ui.Wrap(6);
        void Link(string text, Action click) => actions.Children.Add(Ui.Link(text, click));
        if (!panel.Busy && !panel.FromModel)
        {
            if (App.Settings.Flag("flowword.onlineTranslation.v1"))
                Link(panel.Message.Length > 0 ? "重试解析" : "解析本句", () => _ = ExplainWord(panel, true));
            else Link("翻译服务设置", () => App.Shell?.Open("settings", "model"));
        }
        if (panel.Phrase is { } phrase && !phrase.Equals(hit.Word, StringComparison.OrdinalIgnoreCase) && HasPopupTools)
            Link("看整组表达", () => ToggleExpression(phrase));
        if (!panel.Busy) Link("更多例句", () => ShowWord(hit.Word, hit.Sentence, panel));
        Link("问这个词", () => { CloseWord(); AskCard.OpenFrom(WordHost, hit.Word, hit.Sentence, Source, hit.Language); });
        body.Children.Add(actions);
        wordTip.Show(body);
    }
}
