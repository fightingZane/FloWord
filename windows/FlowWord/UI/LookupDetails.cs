using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI;

internal static partial class LearningViews
{
    // SpeakButton 英语左键美音、右键或 Shift 读英音；其他语言左右键均用对应语言语音
    public static Button SpeakButton(string text, string? language = null)
    {
        var currentLanguage = Speech.ResolveLanguage(text, language);
        Button button = null!;
        button = Ui.IconButton("\uE767", SpeakTooltip(text, currentLanguage), () =>
        {
            var lang = button.Tag as string ?? currentLanguage;
            if (lang != "en") { Speech.Speak(text, british: false, lang); return; }
            var shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift);
            Speech.Speak(text, shift.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down), "en");
        }, 14);
        button.Tag = currentLanguage;
        button.RightTapped += (_, args) =>
        {
            args.Handled = true;
            var lang = button.Tag as string ?? currentLanguage;
            Speech.Speak(text, british: lang == "en", lang);
        };
        return button;
    }

    // UpdateSpeakButton 当翻译或查词回复返回更确切的语言代码时，原地刷新朗读按钮语言与提示
    public static void UpdateSpeakButton(Button button, string text, string? language)
    {
        var resolved = Speech.ResolveLanguage(text, language);
        button.Tag = resolved;
        var tip = SpeakTooltip(text, resolved);
        ToolTipService.SetToolTip(button, tip);
        Ui.AutomationName(button, tip);
    }

    public static string SpeakTooltip(string text, string? language)
    {
        var resolved = Speech.ResolveLanguage(text, language);
        return resolved == "en" ? $"朗读 {text}（左键美音，右键英音）" : $"朗读（{LearningLanguages.Find(resolved).Name}）";
    }

    // SavedSentences 查找本机词本里的原句，附上可用的来源标题
    public static async Task<int> SavedSentences(StackPanel container, string word, int limit, Func<bool> current, double fontSize = 14)
    {
        var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_LOOKUP_LOCAL", ["text"] = word });
        if (!current()) return 0;
        container.Children.Clear();
        if (result["matches"] is not JsonArray matches) return 0;
        foreach (var match in matches.OfType<JsonObject>().Take(limit))
        {
            var row = Ui.Stack(2, Ui.Text(match["sentence"]?.ToString() ?? "", fontSize));
            var title = match["title"]?.ToString() ?? "";
            if (match["source"]?["kind"]?.ToString() == "desktop") title = $"桌面 · {match["source"]?["desktop"]?["process"]}" + (title.Length > 0 ? " · " + title : "");
            if (title.Length > 0) row.Children.Add(Ui.Caption(title));
            container.Children.Add(row);
        }
        return container.Children.Count;
    }

    // WordDetails 先展示本机词典。主窗口已收藏时可直达词条，语境浮层仍可追加本次原句。
    public static StackPanel WordDetails(string raw, Func<string, string, string, string, Task<bool>> save, Func<bool> current, bool compact = false, Action<string>? ask = null, string? language = null, StackPanel? phraseHeading = null,
        string? historyMeaning = null, Action<string>? rememberMeaning = null)
    {
        var resolvedLanguage = Speech.ResolveLanguage(raw, language);
        var definition = WordLookup.Local(raw, resolvedLanguage);
        var word = definition?.Word ?? raw;
        var meaning = definition?.Meaning ?? historyMeaning ?? "";
        var kind = raw.Contains(' ') ? "phrase" : "word";
        var speak = SpeakButton(word, resolvedLanguage);
        var heading = phraseHeading is null ? Ui.Stack(2, Ui.Strong(word, compact ? 19 : 28)) : Ui.Stack(2, phraseHeading);
        if (definition is { Phonetic.Length: > 0 }) heading.Children.Add(Ui.Body2($"/{definition.Phonetic}/"));
        var add = Ui.Button("加入单词本", "\uE734", null, accent: true);
        FrameworkElement head = phraseHeading is null ? Ui.WithAction(heading, compact ? speak : Ui.Row(8, speak, add)) : Ui.Stack(8, heading, Ui.Row(8, speak, add));
        var gloss = Ui.Text(meaning.Length > 0 ? meaning : "离线词典暂未收录释义", compact ? 15 : 17);
        gloss.IsTextSelectionEnabled = true;
        var mineGloss = Ui.Body2("");
        mineGloss.Visibility = Visibility.Collapsed;
        var offline = Ui.Stack(12, head, gloss, mineGloss);
        if (compact) offline.Children.Add(ask is null ? add : Ui.Wrap(6, add, AskCard.AskButton("讲解", () => ask(word))));
        var mine = Ui.Stack(8);
        var sourceCard = Ui.Card(Ui.Stack(10, Ui.Strong("收藏原句", 15), mine), 16);
        sourceCard.Visibility = Visibility.Collapsed;
        var examples = Ui.Stack(8, Skeleton(2));
        var body = Ui.Stack(12, Ui.Card(offline, compact ? 12 : 20), sourceCard);
        var savedId = "";
        JsonObject? savedEntry = null;
        var attach = new HyperlinkButton { Content = "带例句收藏", Padding = new Thickness(4, 2, 4, 2) };
        var practice = Ui.Link("练习这个词", () =>
        {
            if (savedId.Length > 0) App.Shell?.Open("review", new Pages.ReviewPage.PracticeTarget(savedId));
        });
        practice.Visibility = Visibility.Collapsed;
        if (!compact) offline.Children.Add(Ui.Wrap(12, attach, practice));
        var savedLanguage = resolvedLanguage;
        string? exampleRequest = null;
        var saving = false;
        var statusRevision = 0;
        attach.Click += async (_, _) => await WithSentence();

        void SetAction(string id, bool failed = false)
        {
            savedId = id;
            var saved = id.Length > 0;
            practice.Visibility = saved ? Visibility.Visible : Visibility.Collapsed;
            attach.Content = saved ? "补充例句" : "带例句收藏";
            var label = saved ? "查看收藏" : failed ? "重试收藏" : "加入单词本";
            add.Content = Ui.Row(6, Ui.Icon(saved ? "\uE735" : "\uE734", 15), Ui.Text(label));
            Ui.AutomationName(add, saved ? "查看已收藏词条" : label);
            add.IsEnabled = true;
        }

        async Task WithSentence()
        {
            if (saving || !current() || body.XamlRoot is null) return;
            var entry = savedEntry ?? new JsonObject
            {
                ["text"] = word, ["kind"] = kind, ["language"] = resolvedLanguage,
                ["translation"] = meaning.Split('\n')[0], ["partOfSpeech"] = "未分类",
            };
            var version = ++statusRevision;
            var added = await Pages.ExampleEditor.Add(body.XamlRoot, entry);
            if (!current() || version != statusRevision || added is null) return;
            savedEntry = entry;
            savedLanguage = entry["language"]?.ToString() ?? resolvedLanguage;
            SetAction(entry["id"]!.ToString());
            await LoadSaved();
        }

        async Task ReadStatus()
        {
            if (compact || saving || !current()) return;
            var version = ++statusRevision;
            var status = await App.Engine.Send(new JsonObject
            {
                ["type"] = "DESKTOP_BOOK_ENTRY", ["kind"] = kind, ["text"] = word, ["language"] = resolvedLanguage,
            });
            if (!current() || version != statusRevision || saving) return;
            if (status["ok"]?.GetValue<bool>() == true)
            {
                savedLanguage = resolvedLanguage;
                savedEntry = status["entry"] as JsonObject;
                var personal = status["entry"]?["translation"]?.ToString() ?? "";
                mineGloss.Text = $"词本释义    {personal}";
                mineGloss.Visibility = personal.Length > 0 && personal != meaning && personal != definition?.FirstSense ? Visibility.Visible : Visibility.Collapsed;
                SetAction(status["entry"] is JsonObject ? status["id"]!.ToString() : "");
            }
        }
        if (!compact) body.Loaded += async (_, _) => await ReadStatus();
        body.Unloaded += (_, _) =>
        {
            if (exampleRequest is not { } request) return;
            exampleRequest = null;
            examples.Children.Clear();
            examples.Children.Add(Ui.Link("重新加载例句", () => _ = LoadExamples()));
            _ = App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_LOOKUP_CANCEL", ["requestId"] = request });
        };
        add.Click += async (_, _) =>
        {
            if (saving || !current()) return;
            if (savedId.Length > 0)
            {
                App.Shell?.Open("wordbook", new Pages.WordbookPage.EntryTarget(savedId, word, savedLanguage));
                return;
            }
            statusRevision++;
            saving = true;
            add.IsEnabled = false;
            try
            {
                savedLanguage = resolvedLanguage;
                var ok = await save(word, meaning.Split('\n')[0], kind, savedLanguage);
                if (!current()) return;
                if (compact && ok) { add.Content = Ui.Text("已加入"); Ui.AutomationName(add, "已加入单词本"); }
                else if (ok)
                {
                    var status = await App.Engine.Send(new JsonObject { ["type"] = "DESKTOP_BOOK_ENTRY", ["kind"] = kind, ["text"] = word, ["language"] = savedLanguage });
                    if (!current()) return;
                    savedEntry = status["entry"] as JsonObject;
                    SetAction(savedEntry?["id"]?.ToString() ?? "");
                }
                else SetAction("", true);
                if (ok) Motion.Pop(add);
            }
            finally { saving = false; }
        };
        _ = LoadSaved();
        if (App.Settings.Flag("flowword.onlineTranslation.v1"))
        {
            body.Children.Add(Ui.Card(Ui.Stack(8, Ui.Strong("AI 双语例句", 15), examples), 16));
            if (historyMeaning is null) _ = LoadExamples();
            else
            {
                examples.Children.Clear();
                examples.Children.Add(Ui.Link("加载双语例句", () => _ = LoadExamples()));
            }
        }
        else if (meaning.Length == 0)
        {
            offline.Children.Add(Ui.Link("配置联网翻译与例句", () => App.Shell?.Open("settings", "model")));
        }
        return body;

        async Task LoadSaved()
        {
            var count = await SavedSentences(mine, word, compact ? 3 : 8, current);
            if (current()) sourceCard.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        async Task LoadExamples()
        {
            examples.Children.Clear();
            if (!App.Settings.Flag("flowword.onlineTranslation.v1"))
            {
                examples.Children.Add(Ui.Link("联网翻译已关闭，查看设置", () => App.Shell?.Open("settings", "model")));
                return;
            }
            examples.Children.Add(Skeleton(2));
            var request = exampleRequest = Guid.NewGuid().ToString("N");
            var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_LOOKUP", ["text"] = word, ["requestId"] = request });
            if (request != exampleRequest || !current()) return;
            exampleRequest = null;
            examples.Children.Clear();
            if (result["ok"]?.GetValue<bool>() != true)
            {
                examples.Children.Add(Ui.Body2(result["error"]?.ToString() ?? "AI 释义暂不可用。"));
                examples.Children.Add(Ui.Wrap(8, Ui.Link("重试", () => _ = LoadExamples()), Ui.Link("翻译设置", () => App.Shell?.Open("settings", "model"))));
                return;
            }
            if (result["language"]?.ToString() is { Length: > 0 } reply && LearningLanguages.Known(reply) && reply != resolvedLanguage)
            {
                resolvedLanguage = reply;
                UpdateSpeakButton(speak, word, reply);
                _ = ReadStatus();
            }
            if (result["translation"]?.ToString() is { Length: > 0 } translation)
            {
                if (meaning.Length == 0)
                {
                    gloss.Text = meaning = translation;
                    rememberMeaning?.Invoke(translation);
                }
                else examples.Children.Add(Ui.Text(translation, 15));
            }
            foreach (var example in (result["examples"] as JsonArray)?.OfType<JsonObject>() ?? [])
                examples.Children.Add(Ui.Stack(2, Ui.Text(example["sentence"]?.ToString() ?? "", 15), Ui.Body2(example["translation"]?.ToString() ?? "")));
            examples.Children.Add(Ui.Caption("例句由模型生成，仅供参考"));
        }
    }

    // Analysis 默认折叠，首次展开时才请求解析，同一原句重复开合沿用已有结果
    public static Expander Analysis(string text, Func<bool> current)
    {
        var body = Ui.Stack(6);
        var panel = new Expander { Header = "句子结构", Content = body, HorizontalAlignment = HorizontalAlignment.Stretch };
        var requested = false;
        panel.Expanding += async (_, _) =>
        {
            if (requested || !current()) return;
            body.Children.Clear();
            if (!App.Settings.Flag("flowword.onlineTranslation.v1")) { body.Children.Add(Ui.Caption("开启联网翻译后可解析句子结构。")); return; }
            requested = true;
            body.Children.Add(Skeleton(2));
            var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_ANALYZE", ["text"] = text, ["requestId"] = Guid.NewGuid().ToString("N") });
            if (!current()) return;
            body.Children.Clear();
            var ok = result["ok"]?.GetValue<bool>() == true;
            body.Children.Add(ok ? Ui.Text(result["analysis"]?.ToString() ?? "", 14) : Ui.Text(result["error"]?.ToString() ?? "解析失败", 14, null, Ui.Critical));
            requested = ok;
        };
        return panel;
    }
}
