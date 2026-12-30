using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FlowWord.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace FlowWord.UI;

// SentenceView 是框选卡、字幕卡、划词卡共用的学习内容：支持按块保留格式（标题、列表层级、代码行）与段落对照视图。
// 短句沿用「上原文、下译文」；切出 2 组及以上时默认对照，顶部可切换「对照 / 仅原文 / 仅译文」并记住手动选择
internal sealed partial class SentenceView : ICardContent
{
    public const string CaptureDisplayKey = "flowword.captureDisplay.v1";

    public StackPanel Body { get; } = new() { Spacing = 10 };
    public StackPanel Footer { get; } = new() { Spacing = 6 };
    public event Action? Changed;
    public string Text => text;
    public string Translation => translation;
    public string? Language => HasPopupTools ? LearningLanguages.Forced ?? detectedLanguage ?? initialLanguage ?? Detected() : detectedLanguage ?? initialLanguage;
    public bool IsReady => status == "ready";
    public bool IsMultiGroup => units.Count >= 2;
    private bool OnlyCode => units.Count > 0 && units.All(unit => !unit.Translatable);
    public bool TranslateRequested { get; private set; }
    public string Context { get; private set; } = "";
    public DesktopLearningSource? Source { get; set; }
    public Func<Task<byte[]?>>? SavePicture { get; set; }
    public string Tag { get; init; } = "屏幕框选";
    public bool LookupSentence { get; init; }
    public bool PhraseHeading { get; init; }
    public string Caption { get; set; } = "本机识别 · 截图不上传";
    public string RecognizingCaption { get; set; } = "正在本机识别文字 · 截图不上传";
    public double FontSize { get; init; } = 17;
    public Func<FrameworkElement?>? Extra { get; set; }          // 页脚额外一行，例如字幕卡的「重听 / 继续观看」
    public Func<FrameworkElement?>? Neighbors { get; set; }
    public Func<FrameworkElement?>? EmptyAction { get; set; }    // 没有识别出文字时给的补救操作
    private string text = "", translation = "", status = "recognizing", error = "", notice = "";
    private string? initialLanguage, detectedLanguage;
    private List<OcrUnit> units = new();
    private readonly Dictionary<string, string> blockTranslations = new();
    private readonly Dictionary<string, string> failedUnits = new();
    private readonly HashSet<string> retryingUnits = new();
    private string displayMode = "bilingual";
    private string lastSavedId = "";
    private List<string> lastSavedExamTags = new();
    private List<string> lastRecommendedExamTags = new();
    private JsonArray expressions = new();
    private readonly HashSet<string> saved = new();
    private readonly HashSet<(int Version, string Text)> saving = new();
    private WordLookup.Definition? local;
    private string draft = "";
    private readonly Func<JsonObject, Task<JsonObject>> sendTranslation;
    private bool online, translating, explaining, editing, needsSetup;
    private CancellationTokenSource? flight;
    private Expander? analysis;
    private Flyout? wordFlyout;
    private int textVersion;

    public SentenceView() : this(message => App.Engine.Send(message)) { }

    internal SentenceView(Func<JsonObject, Task<JsonObject>> sendTranslation)
    {
        this.sendTranslation = sendTranslation;
        online = App.Settings.Flag("flowword.onlineTranslation.v1");
    }

    private const int EntryLimit = 2000;
    public bool Editing => editing || excerptDialog is not null;
    private bool HasStructuredLayout => units.Count >= 2 || units.Any(unit => unit.Kind != "paragraph" || unit.Level > 0);

    internal int Revision => textVersion;

    public void Recognizing() => ResetText("recognizing", "");

    public void SetEmpty(string message) => ResetText("empty", message);

    private void ResetText(string state, string message)
    {
        Cancel();
        local = null;
        translating = explaining = editing = needsSetup = TranslateRequested = ManuallyEdited = false;
        online = App.Settings.Flag("flowword.onlineTranslation.v1");
        status = state;
        text = Context = translation = draft = notice = "";
        error = message;
        initialLanguage = detectedLanguage = null;
        units.Clear(); blockTranslations.Clear(); failedUnits.Clear(); saved.Clear();
        lastSavedId = ""; lastSavedExamTags.Clear(); lastRecommendedExamTags.Clear();
        expressions = new JsonArray();
        Render();
    }

    // SetLayout 显示切好块的版面结果：多组长文默认对照并应用记住的显示方式，单组短句保持上原文下译文
    public void SetLayout(OcrLayoutResult layout, bool translate, string context = "", string? language = null)
    {
        Cancel(); translating = explaining = editing = needsSetup = false; TranslateRequested = ManuallyEdited = false;
        online = App.Settings.Flag("flowword.onlineTranslation.v1");
        Context = context;
        initialLanguage = LearningLanguages.Known(language) ? language : null;
        detectedLanguage = null;
        units = new List<OcrUnit>(layout.Units);
        blockTranslations.Clear(); failedUnits.Clear(); lastSavedId = ""; lastSavedExamTags.Clear(); lastRecommendedExamTags.Clear();
        text = (layout.Text ?? "").Trim();
        translation = ""; error = ""; notice = ""; expressions = new JsonArray(); saved.Clear();
        displayMode = SavedDisplayMode();
        local = LookupSentence || HasStructuredLayout ? null : WordLookup.Local(text, Language);
        status = text.Length > 0 ? "ready" : "empty";
        Render();
        if (translate && status == "ready" && App.Settings.Flag("flowword.onlineTranslation.v1")) _ = Translate();
    }

    // SetText 显示识别或选中的 value；translate 为真且联网翻译已开启时立即翻译
    public void SetText(string value, bool translate, string context = "", string? language = null, string historyTranslation = "")
    {
        Cancel(); translating = explaining = editing = needsSetup = false; TranslateRequested = ManuallyEdited = false;
        online = App.Settings.Flag("flowword.onlineTranslation.v1");
        Context = context;
        initialLanguage = LearningLanguages.Known(language) ? language : null;
        detectedLanguage = null;
        units.Clear(); blockTranslations.Clear(); failedUnits.Clear(); lastSavedId = ""; lastSavedExamTags.Clear(); lastRecommendedExamTags.Clear();
        text = string.Join('\n', (value ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(line => Regex.Replace(line, "[ \t]+", " ").TrimEnd())).Trim();
        translation = historyTranslation; error = ""; notice = ""; expressions = new JsonArray(); saved.Clear();
        local = LookupSentence || HasStructuredLayout ? null : WordLookup.Local(text, Language);
        status = text.Length > 0 ? "ready" : "empty";
        Render();
        if (translate && status == "ready" && App.Settings.Flag("flowword.onlineTranslation.v1")) _ = Translate();
    }

    public void KeepOriginal(string originalText, string reason)
    {
        SetText(originalText, false, language: LearningLanguages.Forced);
        notice = reason;
        Render();
    }

    public void Cancel() { flight?.Cancel(); retryingUnits.Clear(); textVersion++; analysis = null; wordFlyout?.Hide(); CancelReading(); }

    private static string SavedDisplayMode()
        => App.Settings.Text(CaptureDisplayKey) is "bilingual" or "original" or "translation" ? App.Settings.Text(CaptureDisplayKey)! : "bilingual";

    private async Task ChooseDisplayMode(string mode)
    {
        if (displayMode == mode) { Render(); return; }
        CloseWord();
        displayMode = mode;
        await App.Settings.Set(CaptureDisplayKey, mode);
        Render();
    }

    // Translate 把文字交给已配置的翻译服务；多组长文用 FLOWWORD_TRANSLATE_BLOCKS 按编号批量对照翻译，首屏优先
    public async Task Translate()
    {
        if (OnlyCode) return;
        var sentence = units.Count > 0 ? text : Regex.Replace(text, "\\s+", " ").Trim();
        if (sentence.Length == 0) return;
        TranslateRequested = true;
        needsSetup = false;
        JsonArray ContextArray() => Context.Length == 0 ? new JsonArray() : new JsonArray(Context);
        if (!App.Settings.Flag("flowword.onlineTranslation.v1")) { online = false; error = ""; Render(); return; }
        online = true; flight?.Cancel(); flight = new CancellationTokenSource(); var token = flight.Token;
        translating = true; error = ""; translation = ""; blockTranslations.Clear(); failedUnits.Clear(); retryingUnits.Clear(); expressions = new JsonArray(); Render();
        try
        {
            var provider = await sendTranslation(new JsonObject { ["type"] = "FLOWWORD_PROVIDER_PUBLIC" });
            if (token.IsCancellationRequested) return;
            var mode = provider["mode"]?.ToString();
            if (mode == "off" || (bool?)provider["configured"] == false)
            {
                translating = explaining = false;
                needsSetup = true;
                error = "请先配置翻译服务。现在仍可点词查义、收藏原文。";
                Render();
                return;
            }
            var contextual = mode is "cloud" or "codex-cli";
            explaining = contextual; Render();

            var translatable = units.Where(unit => unit.Translatable).ToList();
            var contextSentence = sentence.Length > 1800 ? sentence[..1800] : sentence;
            Task<JsonObject> RequestContext() => SendTranslation(new JsonObject { ["type"] = "FLOWWORD_CONTEXT", ["sentence"] = contextSentence, ["context"] = ContextArray() }, token);
            // 本机 CLI 只有一个执行槽，先完成正文翻译，再提交重点表达；云端继续并行
            var contextTask = mode == "cloud" ? RequestContext() : null;

            if (IsMultiGroup && translatable.Count >= 1)
            {
                var batches = new List<List<OcrUnit>>();
                if (translatable.Count <= 6) batches.Add(translatable);
                else
                {
                    batches.Add(translatable.Take(4).ToList());
                    for (var i = 4; i < translatable.Count; i += 8) batches.Add(translatable.Skip(i).Take(8).ToList());
                }
                foreach (var batch in batches)
                {
                    if (token.IsCancellationRequested) return;
                    var items = new JsonArray(batch.Select(unit => (JsonNode)new JsonObject { ["id"] = unit.Id, ["text"] = unit.Text }).ToArray());
                    var response = await SendTranslation(new JsonObject { ["type"] = "FLOWWORD_TRANSLATE_BLOCKS", ["units"] = items }, token);
                    if (token.IsCancellationRequested) return;
                    if (response["ok"]?.GetValue<bool>() == true && response["translations"] is JsonObject map)
                    {
                        if (response["language"]?.ToString() is { } blockLang && LearningLanguages.Known(blockLang)) detectedLanguage = blockLang;
                        foreach (var (id, node) in map) if (node?.ToString() is { Length: > 0 } val) blockTranslations[id] = val;
                        var batchFailed = response["failed"] as JsonObject;
                        foreach (var unit in batch)
                            if (!blockTranslations.ContainsKey(unit.Id))
                                failedUnits[unit.Id] = batchFailed?[unit.Id]?.ToString() ?? "这一组翻译失败";
                        translation = FormatTranslationText();
                    }
                    else
                    {
                        var msg = response["error"]?.ToString() ?? "这一组翻译失败";
                        foreach (var unit in batch) failedUnits[unit.Id] = msg;
                    }
                    Render();
                }
                translating = false;
                if (blockTranslations.Count == 0 && failedUnits.Count > 0) error = failedUnits.Values.First();
                if (translation.Length > 0 && Source is { } source) _ = source.Record(sentence, translation);
                Render();
            }
            else
            {
                var translated = await SendTranslation(new JsonObject { ["type"] = "FLOWWORD_TRANSLATE", ["sentence"] = sentence, ["context"] = ContextArray() }, token);
                if (token.IsCancellationRequested) return;
                translating = false;
                if (translated["ok"]?.GetValue<bool>() == true && translated["translation"]?.ToString() is { Length: > 0 } value)
                {
                    if (translated["language"]?.ToString() is { } replyLang && LearningLanguages.Known(replyLang)) detectedLanguage = replyLang;
                    translation = value;
                    if (translatable.Count == 1) blockTranslations[translatable[0].Id] = value;
                    if (Source is { } source) _ = source.Record(sentence, value);
                }
                else error = translated["error"]?.ToString() ?? "暂没有有效中文译文";
                Render();
            }

            if (!contextual || token.IsCancellationRequested) return;
            var explained = await (contextTask ?? RequestContext()); if (token.IsCancellationRequested) return;
            explaining = false;
            if (explained["language"]?.ToString() is { } ctxLang && LearningLanguages.Known(ctxLang)) detectedLanguage = ctxLang;
            if (explained["expressions"] is JsonArray list) expressions = new JsonArray(list.Where(item => item?["text"]?.ToString() is { Length: > 0 } t && sentence.Contains(t, StringComparison.OrdinalIgnoreCase)).Select(item => item!.DeepClone()).ToArray());
            Render();
        }
        catch (Exception failure) { if (token.IsCancellationRequested) return; translating = explaining = false; error = failure.Message; Render(); }
    }

    // SendTranslation 把本卡请求绑定到 token，卡片关闭或切换文字时撤销对应的引擎订阅
    private async Task<JsonObject> SendTranslation(JsonObject message, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var id = Guid.NewGuid().ToString("N");
        message["requestId"] = id;
        using var cancellation = token.Register(() =>
        {
            _ = sendTranslation(new JsonObject { ["type"] = "FLOWWORD_CANCEL", ["requestId"] = id });
        });
        return await sendTranslation(message);
    }

    public void Render()
    {
        UpdateToolbar();
        Body.Children.Clear(); Footer.Children.Clear();
        if (PhraseHeading) { Body.Children.Add(WordLine([], size: 23)); return; }
        if (status == "recognizing") { Body.Children.Add(LearningViews.Skeleton(3)); Body.Children.Add(Ui.Caption(RecognizingCaption)); }
        else if (status == "empty" && !editing)
        {
            Body.Children.Add(Ui.Text(error.Length > 0 ? error : "没有认出英文文字。可以框大一点、框住整行，或放大原文后重试。", 14));
            if (EmptyAction?.Invoke() is { } fix) Body.Children.Add(fix);
            if (HasPopupTools) Body.Children.Add(CorrectionTools());
        }
        else
        {
            if (!HasPopupTools && Neighbors?.Invoke() is { } neighbors) Body.Children.Add(neighbors);
            if (editing)
            {
                var box = new TextBox { Text = draft, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 100, MaxHeight = 260, Header = "修改识别文字" };
                Ui.AutomationName(box, "识别文字");
                box.TextChanged += (_, _) => draft = box.Text;
                Body.Children.Add(box);
                var apply = Ui.Button(QuestionFirst ? "更新并提问" : online ? "更新并翻译" : "应用修改", "\uE73E", null, accent: true);
                apply.IsEnabled = !string.IsNullOrWhiteSpace(draft);
                box.TextChanged += (_, _) => apply.IsEnabled = !string.IsNullOrWhiteSpace(draft);
                apply.Click += async (_, _) =>
                {
                    var value = box.Text.Trim();
                    if (value.Length == 0) return;
                    var version = textVersion;
                    apply.IsEnabled = box.IsEnabled = false;
                    var layout = await OcrService.LayoutText(value);
                    if (!editing || version != textVersion) return;
                    if (layout.Units.Count > 0) SetLayout(layout, online && !QuestionFirst, Context, initialLanguage);
                    else SetText(value, online && !QuestionFirst, Context, initialLanguage);
                    ManuallyEdited = true;
                    if (QuestionFirst) OpenQuestion();
                };
                Body.Children.Add(Ui.Wrap(8, apply, Ui.Button("取消", null, () => { editing = false; Render(); })));
                box.DispatcherQueue.TryEnqueue(() => { if (box.IsLoaded) box.Focus(FocusState.Programmatic); });
                Changed?.Invoke();
                return;
            }
            if (HasPopupTools) RenderReading();
            else
            {
                if (HasStructuredLayout)
                {
                    RenderBlocks();
                    if (!LookupSentence) Body.Children.Add(EditLink());
                }
                else
                {
                    var marks = expressions.OfType<JsonObject>().Select(item => new Mark(item["text"]?.ToString() ?? "", item["meaning"]?.ToString() ?? "", saved.Contains(item["text"]?.ToString() ?? "") ? "saved" : "new"));
                    var original = WordLine(marks, size: local is null ? FontSize : 22, notes: true);
                    Body.Children.Add(local is null ? original : Ui.WithAction(original, LearningViews.SpeakButton(text, Language)));
                    if (local is { } definition)
                    {
                        if (definition.Phonetic.Length > 0) Body.Children.Add(Ui.Caption($"/{definition.Phonetic}/  ·  离线词典"));
                        var gloss = Ui.Text(definition.Meaning, 16);
                        gloss.IsTextSelectionEnabled = true;
                        Body.Children.Add(gloss);
                    }
                    if (!LookupSentence) Body.Children.Add(EditLink());
                }
                if (!IsMultiGroup && translating && translation.Length == 0) Body.Children.Add(LearningViews.Skeleton(2));
                if (!IsMultiGroup && translation.Length > 0) { var block = Ui.Text(translation, 16); block.IsTextSelectionEnabled = true; Body.Children.Add(block); }
                if (!online && !OnlyCode && local is null && translation.Length == 0) Body.Children.Add(OfflineNote());
                foreach (var item in expressions.OfType<JsonObject>())
                {
                    var expressionText = item["text"]?.ToString() ?? "";
                    Body.Children.Add(LearningViews.ExpressionCard(item, saved.Contains(expressionText) ? "saved" : "new", saved.Contains(expressionText), () => Save(expressionText, item["meaning"]?.ToString() ?? "", item["kind"]?.ToString() == "word" ? "word" : "phrase", item["partOfSpeech"]?.ToString() ?? "未分类"),
                        () => AskCard.OpenFrom(Body, expressionText, AskCard.SentenceAround(Context.Length > 0 ? Context : text, expressionText), Source, Language), Language));
                }
                if (explaining) Body.Children.Add(Ui.Caption("正在补充重点表达…"));
                if (online && !OnlyCode && !needsSetup && text.Length is > 0 and <= 1500)
                {
                    var current = textVersion;
                    analysis ??= LearningViews.Analysis(text, () => current == textVersion);
                    Body.Children.Add(analysis);
                }
                if (error.Length > 0)
                {
                    var recovery = needsSetup ? Ui.Button("翻译设置", null, () => App.Shell?.Open("settings", "model")) : Ui.Button("重试", null, () => _ = Translate());
                    Body.Children.Add(new InfoBar { IsOpen = true, Severity = InfoBarSeverity.Warning, Message = error, IsClosable = false, ActionButton = recovery });
                }
            }
            var actions = new WrapPanel { LineSpacing = 4 };
            void Add(FrameworkElement element) { element.Margin = new Thickness(0, 0, 4, 0); actions.Children.Add(element); }
            if (LookupSentence) Add(LearningViews.SpeakButton(text, Language));
            if (needsSetup) Add(Ui.Button("重试", "\uE72C", () => _ = Translate()));
            if (online && !OnlyCode && translation.Length == 0 && !translating && error.Length == 0) Add(Ui.Button("翻译", "\uE8C1", () => _ = Translate(), accent: true));
            if (translation.Length > 0) Add(Ui.Button("复制译文", "\uE8C8", () => Copy(translation, "译文")));
            if (IsMultiGroup && blockTranslations.Count > 0) Add(Ui.Button("复制对照", "\uE8C8", () => Copy(FormatBilingualText(), "对照")));
            Add(Ui.Button("复制原文", "\uE8C8", () => Copy(text, "原文")));
            if (text.Length > EntryLimit || IncompleteTranslation)
                Add(Ui.Button("选段收藏", "\uE734", () => _ = SaveExcerpt(), accent: !online));
            else
            {
                var done = saved.Contains(text);
                var savingText = saving.Contains((textVersion, text));
                var add = Ui.Button(done ? "已收藏" : savingText ? "收藏中…" : LookupSentence ? "收藏整句" : "收藏", done ? "\uE735" : "\uE734", null, accent: !done && !online);
                add.IsEnabled = !done && !savingText;
                add.Click += async (_, _) =>
                {
                    add.IsEnabled = false;
                    add.Content = Ui.Text("收藏中…");
                    await SaveCurrent();
                };
                Add(add);
            }
            if (!LookupSentence) Add(Ui.IconButton("\uE8A7", "在主窗口打开（查词翻译页）", () => App.Shell?.OpenLookup(text), 14));
            Footer.Children.Add(actions);
        }
        if (Extra?.Invoke() is { } extra) Footer.Children.Add(extra);
        if (lastSavedId.Length > 0 && lastSavedExamTags.Count > 0 && notice.StartsWith("已归入"))
        {
            var editTags = Ui.Link("修改分类", () => ShowExamTagEditor());
            editTags.FontSize = 12;
            Footer.Children.Add(Ui.Row(6, Ui.Caption("已归入：" + string.Join(" · ", lastSavedExamTags)), editTags));
        }
        else if (notice.Length > 0 || !HasPopupTools || Extra is not null) Footer.Children.Add(Ui.Caption(notice.Length > 0 ? notice : !online && status == "ready" ? "本机处理 · 未发送原文" : Caption));
        Changed?.Invoke();
    }

    private HyperlinkButton EditLink() => Ui.Link(status == "empty" ? "手动输入" : "修改文字", BeginCorrection);

    // 打开输入框时原文尚未改变，取消编辑应能回到同一段问答。应用修改才通过 SetLayout/SetText 清理会话。
    private void BeginCorrection()
    {
        CloseWord();
        flight?.Cancel();
        flight = null;
        retryingUnits.Clear();
        translating = explaining = false;
        draft = text;
        editing = true;
        Render();
    }

    // 译文尚未齐全时只开放分段收藏，避免半份译文成为整篇的复习答案。
    private bool IncompleteTranslation => IsMultiGroup && (translating || failedUnits.Count > 0);

    // SaveCurrent 收藏原文时优先用有效译文，单词和短语可直接保存本机释义
    public Task<bool> SaveCurrent()
    {
        if (IncompleteTranslation) return Task.FromResult(false);
        var kind = LookupSentence ? "sentence" : Kind(text);
        var meaning = translation.Length > 0 ? translation : local?.FirstSense ?? "";
        return Save(text, meaning, kind, kind == "sentence" ? "句子" : "未分类");
    }

    private async Task RetryUnit(OcrUnit unit)
    {
        var version = textVersion;
        if (!App.Settings.Flag("flowword.onlineTranslation.v1")) { online = false; error = ""; Render(); return; }
        if (!failedUnits.ContainsKey(unit.Id) || !retryingUnits.Add(unit.Id)) return;
        var token = (flight ??= new CancellationTokenSource()).Token;
        bool Current() => version == textVersion && !token.IsCancellationRequested;
        Render();
        try
        {
            var translated = await SendTranslation(new JsonObject
            {
                ["type"] = "FLOWWORD_TRANSLATE", ["sentence"] = unit.Text, ["context"] = new JsonArray(),
            }, token);
            if (!Current()) return;
            if (translated["ok"]?.GetValue<bool>() == true && translated["translation"]?.ToString() is { Length: > 0 } value)
            {
                failedUnits.Remove(unit.Id);
                blockTranslations[unit.Id] = value;
                translation = FormatTranslationText();
                error = "";
            }
            else failedUnits[unit.Id] = translated["error"]?.ToString() ?? "补译失败";
        }
        catch (Exception ex) { if (Current()) failedUnits[unit.Id] = ex.Message; }
        finally
        {
            if (Current()) { retryingUnits.Remove(unit.Id); Render(); }
        }
    }

    private static readonly string[] AllExamTags = ["词义辨析", "固定搭配", "短语动词", "语法结构", "听力理解", "写作表达", "四级", "六级", "考研", "雅思", "托福"];

    private void ShowExamTagEditor()
    {
        if (lastSavedId.Length == 0) return;
        var selectedTags = new HashSet<string>(lastSavedExamTags);
        var panel = Ui.Stack(6, Ui.Strong("修改考点分类", 13));
        var grid = new WrapPanel { LineSpacing = 4 };
        foreach (var tag in AllExamTags)
        {
            var box = new CheckBox { Content = tag, IsChecked = selectedTags.Contains(tag), MinWidth = 92 };
            box.Checked += (_, _) => selectedTags.Add(tag);
            box.Unchecked += (_, _) => selectedTags.Remove(tag);
            grid.Children.Add(box);
        }
        panel.Children.Add(grid);
        Flyout? flyout = null;
        var saveBtn = Ui.Button("保存分类", null, async () =>
        {
            var updated = selectedTags.ToList();
            var dismissed = lastRecommendedExamTags.Where(tag => !selectedTags.Contains(tag)).ToList();
            var patch = new JsonObject { ["examTags"] = new JsonArray(updated.Select(t => (JsonNode)JsonValue.Create(t)!).ToArray()) };
            await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_BATCH", ["ids"] = new JsonArray(lastSavedId), ["patch"] = patch });
            if (dismissed.Count > 0)
                await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_STUDY_TAG_SETTINGS", ["dismissed"] = new JsonArray(dismissed.Select(t => (JsonNode)JsonValue.Create(t)!).ToArray()) });
            lastSavedExamTags = updated;
            notice = updated.Count > 0 ? "已归入：" + string.Join(" · ", updated) : "已更新分类";
            flyout?.Hide();
            Render();
        }, accent: true);
        panel.Children.Add(saveBtn);
        flyout = new Flyout { Content = new ScrollViewer { Content = panel, Width = 310, MaxHeight = 320 } };
        flyout.ShowAt(Footer, new FlyoutShowOptions { Placement = FlyoutPlacementMode.Top });
    }

    private void RenderBlocks()
    {
        if (IsMultiGroup)
        {
            var tabs = Ui.Row(4);
            foreach (var (mode, label) in new[] { ("bilingual", "对照"), ("original", "仅原文"), ("translation", "仅译文") })
            {
                var active = displayMode == mode;
                var button = new ToggleButton
                {
                    Content = label,
                    IsChecked = active,
                    Padding = new Thickness(10, 3, 10, 4),
                    FontSize = 12,
                    MinHeight = 26,
                };
                Ui.AutomationName(button, "长文显示：" + label);
                button.Click += (_, _) => _ = ChooseDisplayMode(mode);
                tabs.Children.Add(button);
            }
            Body.Children.Add(tabs);
        }

        var marks = expressions.OfType<JsonObject>().Select(item => new Mark(item["text"]?.ToString() ?? "", item["meaning"]?.ToString() ?? "", saved.Contains(item["text"]?.ToString() ?? "") ? "saved" : "new")).ToList();
        // 长文默认使用与短句相同的正文和可点选表达，按需切换到逐词旁注。
        FrameworkElement Paragraph(OcrUnit unit, double size) =>
            WordLine(marks, unit.Text, size, unit.Id, !HasPopupTools || annotate);
        var listPanel = Ui.Stack(8);
        for (var i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            var blockPanel = Ui.Stack(4);
            blockPanel.Margin = new Thickness(unit.Level * 16, unit.Kind == "heading" && i > 0 ? 6 : 0, 0, 0);
            var hasZh = unit.Translatable && blockTranslations.TryGetValue(unit.Id, out var zh) && zh.Length > 0;
            var showOriginal = !IsMultiGroup || displayMode != "translation" || !hasZh;
            // 单组弹窗已经在最上方给出完整译文，列表项和标题不再重复一遍。
            var showZh = unit.Translatable && (IsMultiGroup ? displayMode != "original" : !HasPopupTools && hasZh);

            if (showOriginal)
            {
                if (unit.Kind == "code")
                {
                    var code = new TextBlock
                    {
                        Text = unit.Text,
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 13,
                        TextWrapping = TextWrapping.Wrap,
                        IsTextSelectionEnabled = true,
                    };
                    blockPanel.Children.Add(new Border
                    {
                        Child = code,
                        Padding = new Thickness(8, 5, 8, 5),
                        CornerRadius = new CornerRadius(5),
                        Background = Ui.Subtle,
                        BorderBrush = Ui.CardStroke,
                        BorderThickness = new Thickness(1),
                    });
                }
                else if (unit.Kind == "list")
                {
                    var row = new Grid { ColumnSpacing = 6 };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    var bullet = Ui.Text(unit.Marker ?? "•", FontSize, FontWeights.SemiBold, Ui.Secondary, wrap: false);
                    row.Children.Add(bullet);
                    var content = Paragraph(unit, FontSize - 1);
                    Grid.SetColumn(content, 1); row.Children.Add(content);
                    blockPanel.Children.Add(row);
                }
                else
                {
                    var size = unit.Kind == "heading" ? FontSize + 1 : FontSize - 1;
                    blockPanel.Children.Add(Paragraph(unit, size));
                }
            }

            if (showZh)
            {
                if (hasZh)
                {
                    var zhText = displayMode == "translation" && unit.Kind == "list" ? $"{unit.Marker ?? "•"} {blockTranslations[unit.Id]}" : blockTranslations[unit.Id];
                    var block = Ui.Text(zhText, Math.Max(13, FontSize - 2), null, Ui.Secondary);
                    block.IsTextSelectionEnabled = true;
                    blockPanel.Children.Add(new Border
                    {
                        Child = block,
                        BorderBrush = Ui.Accent,
                        BorderThickness = new Thickness(2, 0, 0, 0),
                        Padding = new Thickness(10, 1, 0, 1),
                        Margin = new Thickness(unit.Kind == "list" && showOriginal ? 14 : 0, 0, 0, 0),
                    });
                }
                else if (retryingUnits.Contains(unit.Id)) blockPanel.Children.Add(Ui.Caption("正在补译这段…"));
                else if (failedUnits.TryGetValue(unit.Id, out var unitErr))
                {
                    var captured = unit;
                    var retryLink = Ui.Link("重试这段", () => _ = RetryUnit(captured));
                    Ui.AutomationName(retryLink, $"重试第 {i + 1} 段");
                    retryLink.FontSize = 12;
                    blockPanel.Children.Add(Ui.WithAction(Ui.Caption(unitErr), retryLink, 6));
                }
                else if (translating)
                {
                    blockPanel.Children.Add(new Border
                    {
                        Height = 11,
                        Width = 220,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        CornerRadius = new CornerRadius(4),
                        Background = Ui.Subtle,
                        Margin = new Thickness(unit.Kind == "list" && showOriginal ? 14 : 0, 2, 0, 2),
                    });
                }
            }

            if (IsMultiGroup && unit.Translatable && hasZh && unit.Text.Length <= EntryLimit)
            {
                var captured = unit;
                var capturedZh = blockTranslations[unit.Id];
                var saveUnit = Ui.Link(saved.Contains(captured.Text) ? "已收藏" : "收藏这几句", () => _ = Save(captured.Text, capturedZh, "sentence", "句子", captured.Text, capturedZh, includePicture: false));
                saveUnit.FontSize = 12;
                saveUnit.IsEnabled = !saved.Contains(captured.Text);
                blockPanel.Children.Add(saveUnit);
            }

            listPanel.Children.Add(blockPanel);
        }
        Body.Children.Add(listPanel);
    }

    private string FormatTranslationText()
    {
        var sb = new StringBuilder();
        OcrUnit? prev = null;
        foreach (var unit in units)
        {
            var value = unit.Translatable ? (blockTranslations.TryGetValue(unit.Id, out var zh) ? zh.Trim() : "") : unit.Text;
            if (value.Length == 0) continue;
            if (sb.Length > 0 && prev is not null) sb.Append(SeparatorBetween(prev, unit));
            var indent = unit.Level > 0 ? new string(' ', unit.Level * 2) : "";
            sb.Append(indent);
            if (unit.Kind == "list") sb.Append(unit.Marker ?? "•").Append(' ');
            sb.Append(value);
            prev = unit;
        }
        return sb.ToString();
    }

    private string FormatBilingualText()
    {
        var sb = new StringBuilder();
        for (var i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            if (i > 0) sb.Append("\n\n");
            var indent = unit.Level > 0 ? new string(' ', unit.Level * 2) : "";
            sb.Append(indent);
            if (unit.Kind == "list") sb.Append(unit.Marker ?? "•").Append(' ');
            sb.Append(unit.Text);
            if (unit.Translatable && blockTranslations.TryGetValue(unit.Id, out var zh) && zh.Trim().Length > 0)
                sb.Append('\n').Append(indent).Append(zh.Trim());
        }
        return sb.ToString();
    }

    private static string SeparatorBetween(OcrUnit prev, OcrUnit next)
    {
        if (prev.BlockId == next.BlockId) return "\n";
        if (prev.Kind == "heading") return "\n";
        if (prev.Kind == "list" && next.Kind is "list" or "code") return "\n";
        if (prev.Kind == "code" && next.Kind == "code") return "\n";
        if (prev.Kind == "paragraph" && next.Kind == "list") return "\n";
        return "\n\n";
    }

    private static string Kind(string value) => Regex.IsMatch(value, "[.!?][\"'”’)]?$") || value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 4 ? "sentence" : value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length == 1 ? "word" : "phrase";

    private Border OfflineNote()
    {
        var hint = Ui.Body2("点单词查离线释义。翻译整句需要联网。");
        var turnOn = Ui.Link("开启联网并翻译", async () => { await App.Settings.Set("flowword.onlineTranslation.v1", true); App.Engine.Broadcast(new JsonObject { ["storage"] = new JsonObject { ["flowword.onlineTranslation.v1"] = true } }, App.Settings); online = true; await Translate(); });
        return new Border { Child = Ui.Stack(4, hint, Ui.Wrap(8, turnOn, Ui.Link("翻译设置", () => App.Shell?.Open("settings", "model")))), Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(6), Background = Ui.Subtle };
    }

    // ShowWord 点原文单词时打开完整查词视图，可直接加入单词本或交给 AI 讲解；sentence 是单词所在的段落，省略时用整段原文
    private void ShowWord(string word, string? sentence = null, WordPanel? focused = null)
    {
        wordFlyout?.Hide();
        var version = textVersion;
        var active = true;
        var unitMeaning = sentence is null ? null : units.FirstOrDefault(item => item.Text == sentence) is { } unit && blockTranslations.TryGetValue(unit.Id, out var zh) ? zh : "";
        var panel = LearningViews.WordDetails(word, (value, meaning, kind, language) =>
            version != textVersion ? Task.FromResult(false) : focused is not null ? BookmarkWord(focused)
                : Save(value, meaning, kind, "未分类", sentence, unitMeaning, language),
            () => active && version == textVersion && (focused is null || this.word == focused), compact: true,
            ask: value => { wordFlyout?.Hide(); AskCard.OpenFrom(WordHost, value, AskCard.SentenceAround(sentence ?? (Context.Length > 0 ? Context : text), value), Source, focused?.Hit.Language ?? Language, explain: true); }, language: focused?.Hit.Language ?? Language);
        var flyout = new Flyout { Content = new ScrollViewer { Content = panel, Width = 320, MaxHeight = 420, HorizontalScrollMode = ScrollMode.Disabled } };
        flyout.Closed += (_, _) =>
        {
            active = false;
            if (wordFlyout != flyout) return;
            wordFlyout = null;
            if (focused is not null && this.word == focused) CloseWord();
        };
        wordFlyout = flyout;
        flyout.ShowAt(WordHost, new FlyoutShowOptions { Placement = FlyoutPlacementMode.Bottom });
    }

    public async Task<bool> Save(string value, string meaning, string kind, string part, string? unitContext = null, string? unitTranslation = null, string? entryLanguage = null, bool includePicture = true, int? wordStart = null, string? wordMeaning = null)
    {
        var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        var version = textVersion;
        if (!saving.Add((version, value))) return false;
        var context = unitContext ?? (Context.Length > 0 ? Context : text);
        if (context.Length > 2000) context = AskCard.SentenceAround(context, value);
        var ctxTranslation = unitContext is not null ? (unitTranslation ?? meaning) : (Context.Length == 0 ? translation : "");
        var source = Source ?? ((LookupSentence || word is not null) && kind != "sentence" ? new DesktopLearningSource("FloWord", LookupSentence ? "查词与翻译" : Tag, "selection") : null);
        var contexts = source is not null && context.Length is > 0 and <= 2000 ? new JsonArray(source.Context(context, ctxTranslation)) : new JsonArray();
        if (wordStart is int position && contexts.FirstOrDefault() is JsonObject occurrence)
            occurrence["wordStart"] = position;
        var picture = includePicture ? SavePicture : null;
        var entry = new JsonObject { ["id"] = "", ["kind"] = kind, ["text"] = value, ["lemma"] = value, ["translation"] = meaning, ["partOfSpeech"] = part, ["tags"] = new JsonArray(Tag), ["examTags"] = new JsonArray(), ["contexts"] = contexts, ["createdAt"] = now, ["updatedAt"] = now };
        if ((entryLanguage ?? Language) is { } lang) entry["language"] = lang;
        JsonObject result;
        try
        {
            var request = new JsonObject { ["type"] = "FLOWWORD_BOOK_SAVE", ["entry"] = entry, ["autoExamTags"] = true, ["fillMissingMeaning"] = true };
            if (wordMeaning is not null && contexts.Count == 1) request["wordMeaning"] = wordMeaning;
            result = await App.Engine.Send(request, picture: picture, includeStoredPicture: includePicture);
        }
        catch (Exception failure) { result = new JsonObject { ["ok"] = false, ["error"] = failure.Message }; }
        finally { saving.Remove((version, value)); }
        var ok = result["ok"]?.GetValue<bool>() == true;
        if (version == textVersion)
        {
            if (ok)
            {
                saved.Add(value);
                lastSavedId = result["entry"]?["id"]?.ToString() ?? "";
                lastSavedExamTags = (result["entry"]?["examTags"] as JsonArray)?.Select(item => item?.ToString()).OfType<string>().ToList() ?? new();
                lastRecommendedExamTags = new List<string>(lastSavedExamTags);
            }
            if (inReview)
            {
                if (!ok) App.Shell?.Notice(result["error"]?.ToString() ?? "收藏失败", true);
                return ok;
            }
            notice = ok ? (lastSavedExamTags.Count > 0 ? "已归入：" + string.Join(" · ", lastSavedExamTags) : "已加入单词本") : result["error"]?.ToString() ?? "收藏失败";
            Render();
        }
        return ok;
    }

    private void Copy(string value, string label)
    {
        ClipboardGrab.WriteText(value);
        notice = "已复制" + label; Render();
    }
}

// WordLookup 离线词典查词，查不到原形时依次尝试去掉复数、过去式、进行时等词尾
internal static class WordLookup
{
    internal sealed record Definition(string Word, string Meaning, string Phonetic)
    {
        public string FirstSense => Meaning.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
    }

    // 本地词典仅覆盖英语。不要把带重音的词、数字或代码截成无关英文片段
    public static Definition? Local(string raw, string? language = null)
    {
        if (raw.Length is 0 or > 80 || !Regex.IsMatch(raw, @"^[A-Za-z]+(?:[ '’\-][A-Za-z]+)*$") || Speech.ResolveLanguage(raw, language) != "en") return null;
        var (word, item) = raw.Contains(' ') ? (raw, App.Dictionary.Lookup(raw)) : Find(raw);
        if (item?["translation"]?.ToString().Trim() is not { Length: > 0 } meaning) return null;
        return new Definition(word, meaning, item["phonetic"]?.ToString() ?? "");
    }

    public static (string Word, JsonObject? Entry) Find(string raw)
    {
        var word = Regex.Replace(raw ?? "", "^[^A-Za-z]+|[^A-Za-z]+$", "").Replace('’', '\'');
        if (word.EndsWith("'s", StringComparison.OrdinalIgnoreCase)) word = word[..^2];
        var lower = word.ToLowerInvariant();
        var candidates = new List<string> { word, lower };
        if (lower.EndsWith("ies") && lower.Length > 4) candidates.Add(lower[..^3] + "y");
        if (lower.EndsWith("es") && lower.Length > 3) candidates.Add(lower[..^2]);
        if (lower.EndsWith('s') && lower.Length > 3) candidates.Add(lower[..^1]);
        if (lower.EndsWith("ied") && lower.Length > 4) candidates.Add(lower[..^3] + "y");
        if (lower.EndsWith("ed") && lower.Length > 4) { candidates.Add(lower[..^2]); candidates.Add(lower[..^1]); if (lower.Length > 5 && lower[^3] == lower[^4]) candidates.Add(lower[..^3]); }
        if (lower.EndsWith("ing") && lower.Length > 5) { candidates.Add(lower[..^3]); candidates.Add(lower[..^3] + "e"); if (lower[^4] == lower[^5]) candidates.Add(lower[..^4]); }
        if (lower.EndsWith("er") && lower.Length > 4) candidates.Add(lower[..^2]);
        if (lower.EndsWith("est") && lower.Length > 5) candidates.Add(lower[..^3]);
        if (lower.EndsWith("ly") && lower.Length > 4) candidates.Add(lower[..^2]);
        foreach (var candidate in candidates.Distinct()) if (App.Dictionary.Lookup(candidate) is JsonObject entry) return (candidate == lower || candidate == word ? word : candidate, entry);
        return (word, null);
    }
}
