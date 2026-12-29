using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI.Pages;

// 在用户输入的原句中选取词形，按 FloWord 窗口内的实际选区归档，不伪造网址或视频位置。
internal static class ExampleEditor
{
    public static async Task<JsonObject?> Add(XamlRoot root, JsonObject entry, JsonObject? suggested = null)
    {
        var term = entry["text"]!.ToString();
        var id = entry["id"]?.ToString();
        var sentence = new TextBox
        {
            Header = "原句", PlaceholderText = $"输入或粘贴包含 {term} 的完整句子",
            TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 88, MaxHeight = 170, MaxLength = 2000,
        };
        var contextual = new TextBox { Header = "本句词义（选填）", PlaceholderText = "这个词在这里是什么意思？", TextWrapping = TextWrapping.Wrap, MaxLength = 300 };
        var translation = new TextBox { Header = "整句译文（选填）", TextWrapping = TextWrapping.Wrap, MaxLength = 2000 };
        Ui.AutomationName(sentence, "例句原文");
        Ui.AutomationName(translation, "例句译文");
        Ui.AutomationName(contextual, "例句词义");
        const string instruction = "原句和译文保存在本机。添加例句不会改变复习进度。";
        var hint = Ui.Body2(instruction);
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = id is null ? $"带例句收藏 {term}" : $"给 {term} 补充例句",
            PrimaryButtonText = id is null ? "收藏词和例句" : "保存例句", CloseButtonText = "取消",
            Content = Ui.Stack(12, sentence, contextual, translation, hint), IsPrimaryButtonEnabled = false,
        };
        sentence.TextChanged += (_, _) =>
        {
            dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(sentence.Text);
            hint.Text = instruction;
            hint.Foreground = Ui.Secondary;
        };
        if (suggested is not null)
        {
            sentence.Text = suggested["sentence"]?.ToString() ?? "";
            translation.Text = suggested["translation"]?.ToString() ?? "";
            dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(sentence.Text);
        }
        JsonObject? added = null;
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var pending = args.GetDeferral();
            args.Cancel = true;
            try
            {
                var raw = sentence.Text.Trim();
                var zh = translation.Text.Trim();
                var meaning = contextual.Text.Trim();
                var check = await App.Engine.Send(new JsonObject
                {
                    ["type"] = "DESKTOP_EXAMPLE_CHECK", ["id"] = id, ["draft"] = id is null ? entry.DeepClone() : null, ["sentence"] = raw,
                });
                if (check["example"] is not JsonObject example || example["originalRange"] is not JsonObject range)
                {
                    hint.Text = check["error"]?.ToString() ?? "请在句子里用到这个词。";
                    hint.Foreground = Ui.Critical;
                    return;
                }
                if (raw != sentence.Text.Trim() || zh != translation.Text.Trim() || meaning != contextual.Text.Trim()) return;
                var start = (int)range["start"]!;
                sentence.Select(sentence.Text.Length - sentence.Text.TrimStart().Length + start, (int)range["end"]! - start);
                var update = (JsonObject)entry.DeepClone();
                // 补例句不提交复习数据，由保存事务原样保留已有计划。
                if (id is not null) update.Remove("review");
                var source = new DesktopLearningSource("FloWord", "我的例句", "selection");
                var items = (update["contexts"] as JsonArray)?.OfType<JsonObject>()
                    .Where(item => !IsOwnExample(item) || item["sentence"]?.ToString() != raw).TakeLast(7)
                    .Select(item => item.DeepClone()).ToArray() ?? Array.Empty<JsonNode>();
                update["contexts"] = new JsonArray(items) { source.Context(raw, zh) };
                var saved = await App.Engine.Send(new JsonObject
                {
                    ["type"] = "FLOWWORD_BOOK_SAVE", ["entry"] = update, ["replaceId"] = id, ["exampleMeaning"] = meaning, ["fillMissingMeaning"] = true,
                });
                if (saved["ok"]?.GetValue<bool>() != true || saved["entry"] is not JsonObject current)
                {
                    hint.Text = saved["error"]?.ToString() ?? "保存失败，请重试。";
                    hint.Foreground = Ui.Critical;
                    return;
                }
                entry["id"] = current["id"]?.DeepClone();
                entry["updatedAt"] = current["updatedAt"]?.DeepClone();
                entry["contexts"] = current["contexts"]?.DeepClone();
                added = (JsonObject)example.DeepClone();
                added["translation"] = zh;
                added["title"] = "我的例句";
                added["meaning"] = meaning;
                var rows = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_OCCURRENCES", ["id"] = entry["id"]!.ToString() });
                var occurrence = (rows["occurrences"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(row =>
                    row["capture"] is JsonObject capture && IsOwnExample(capture) && capture["sentence"]?.ToString() == raw);
                if (occurrence is not null)
                {
                    added["id"] = occurrence["id"]?.DeepClone();
                    added["occurrenceId"] = occurrence["id"]?.DeepClone();
                    added["meaning"] = occurrence["translation"]?.DeepClone();
                }
                args.Cancel = false;
            }
            finally { pending.Complete(); }
        };
        await dialog.ShowAsync();
        return added;
    }

    // 单独修正某一次出现的词义，不修改词条通用释义或其他来源
    public static async Task<string?> EditMeaning(XamlRoot root, string id, string original, string meaning)
    {
        var input = new TextBox
        {
            Header = "本句词义", Text = meaning, MaxLength = 6000, TextWrapping = TextWrapping.Wrap, MaxHeight = 160,
        };
        Ui.AutomationName(input, "本句词义");
        var label = Ui.Body2("只改这句话里的意思，保留词本释义和其他例句。");
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = "修改本句词义", PrimaryButtonText = "保存词义", CloseButtonText = "取消",
            IsPrimaryButtonEnabled = false, Content = Ui.Stack(12, Ui.Text(original, 17), input, label),
        };
        input.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = input.Text.Trim().Length > 0 && input.Text.Trim() != meaning;
        string? updated = null;
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var pending = args.GetDeferral();
            args.Cancel = true;
            try
            {
                var result = await App.Engine.Send(new JsonObject
                {
                    ["type"] = "FLOWWORD_OCCURRENCE_UPDATE", ["id"] = id, ["translation"] = input.Text.Trim(),
                });
                if (result["ok"]?.GetValue<bool>() != true)
                {
                    label.Text = result["error"]?.ToString() ?? "未能保存，请重试。";
                    label.Foreground = Ui.Critical;
                    return;
                }
                updated = result["occurrence"]?["translation"]?.ToString();
                args.Cancel = false;
            }
            finally { pending.Complete(); }
        };
        await dialog.ShowAsync();
        return updated;
    }

    private static bool IsOwnExample(JsonObject item) =>
        string.Equals(item["source"]?["desktop"]?["process"]?.ToString(), "FloWord", StringComparison.OrdinalIgnoreCase)
        && item["title"]?.ToString() == "我的例句";
}
