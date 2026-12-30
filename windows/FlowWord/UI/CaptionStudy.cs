using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI;

internal static partial class LiveTranslation
{
    private sealed partial class Strip
    {
        private readonly Button study;
        private readonly Dictionary<long, string> favorites = [];
        private readonly HashSet<long> pending = [];
        private int studySession, messageVersion;
        private string studyMessage = "";
        private (long Line, JsonObject Entry)? waitingMeaning;

        private void ClearStudy()
        {
            studySession++;
            messageVersion++;
            studyMessage = "";
            pending.Clear();
            favorites.Clear();
            waitingMeaning = null;
        }

        private static bool LearnOriginal(CaptionHistory.Line line) => LearningLanguages.Known(line.Origin.Source);

        private static string? Unavailable(CaptionHistory.Line line)
        {
            if (line.Original.Length == 0) return "等字幕出现后可以收藏";
            if (line.Original.Length > 2000 || line.Translation.Length > (LearnOriginal(line) ? 6000 : 2000))
                return "这句太长，请复制后分段收藏";
            if (LearnOriginal(line)) return null;
            if (!LearningLanguages.Known(line.Origin.Target)) return "请选择一门外语作为原文或译文";
            return line.Translation.Length == 0 ? "外语译文出现后可以收藏" : null;
        }

        private void PaintStudy(CaptionHistory.Line item)
        {
            if (favorites.Count > history.Count)
                foreach (var id in favorites.Keys.Where(id => !history.Contains(id)).ToArray()) favorites.Remove(id);
            status.Text = studyMessage.Length > 0 ? studyMessage : history.Held ? "回看中" : caption;
            var stored = favorites.ContainsKey(item.Id);
            var unavailable = pending.Contains(item.Id) ? "正在收藏" : stored ? null : Unavailable(item);
            var label = unavailable ?? (stored ? "练习收藏的字幕" : "收藏当前字幕");
            study.IsEnabled = unavailable is null;
            if (study.Tag as string == label) return;
            study.Tag = label;
            study.Content = stored ? Ui.Icon("\uE735", 15, Ui.Accent) : Ui.Icon("\uE734", 15);
            Ui.AutomationName(study, label);
            ToolTipService.SetToolTip(study, stored ? "已收藏 · 练习这句" : label);
        }

        private async void StudyNotice(string message)
        {
            var version = ++messageVersion;
            status.Text = studyMessage = message;
            await Task.Delay(1600);
            if (version != messageVersion) return;
            studyMessage = "";
            status.Text = history.Held ? "回看中" : caption;
        }

        // 先把可见原句存下来。如果同一句正在翻译，用原保存版本补一次空释义。
        // replaceId 会在词本事务中核对 updatedAt，用户在此期间编辑、删除或评分时放弃补写。
        private void CheckLateTranslation()
        {
            if (waitingMeaning is not { } task) return;
            var line = history.Current;
            if (task.Line != line.Id) { waitingMeaning = null; return; }
            if (line.Translation.Length == 0) return;
            waitingMeaning = null;
            if (line.Translation.Length > 6000) return;
            var entry = task.Entry;
            entry["translation"] = line.Translation;
            if (entry["contexts"] is JsonArray contexts)
            {
                foreach (var context in contexts.OfType<JsonObject>())
                {
                    if (context["sentence"]?.ToString() == line.Original &&
                        context["title"]?.ToString() == (line.Origin.Speech ? "实时字幕 · 本地听写" : "实时字幕 · 字幕文件") &&
                        (double?)context["time"] == line.Origin.Seconds && string.IsNullOrEmpty(context["translation"]?.ToString()))
                        context["translation"] = line.Translation;
                }
            }
            _ = FillTranslation(entry, task.Line, studySession);
        }

        private async Task FillTranslation(JsonObject entry, long lineId, int run)
        {
            try
            {
                var result = await App.Engine.Send(new JsonObject
                {
                    ["type"] = "FLOWWORD_BOOK_SAVE", ["entry"] = entry, ["replaceId"] = entry["id"]!.ToString(),
                    ["preserveCaptures"] = true,
                });
                if (run == studySession && history.Visible.Id == lineId && result["ok"]?.GetValue<bool>() == true)
                    StudyNotice("已补译文");
            }
            catch (Exception) { /* 原句已保存，不重试，以免覆盖用户随后修改的内容。 */ }
        }

        private async void SaveOrPractice()
        {
            // 整次操作只读取点击时那一行，避免网络响应、下一句或新的识别语言串入收藏。
            var item = history.Visible;
            if (!Active || item.Original.Length == 0 || pending.Contains(item.Id)) return;
            if (favorites.TryGetValue(item.Id, out var saved))
            {
                App.Shell?.Open("review", new Pages.ReviewPage.PracticeTarget(saved));
                return;
            }
            if (Unavailable(item) is not null) return;
            var origin = item.Origin;
            var original = LearnOriginal(item);
            var text = original ? item.Original : item.Translation;
            var meaning = original ? item.Translation : item.Original;
            var language = original ? origin.Source : origin.Target;
            var sourceInfo = new DesktopLearningSource("FloWord", origin.Speech ? "实时字幕 · 本地听写" : "实时字幕 · 字幕文件",
                origin.Speech ? "live-captions" : "subtitle", origin.Seconds);
            var entry = new JsonObject
            {
                ["kind"] = "sentence", ["language"] = language, ["text"] = text, ["translation"] = meaning,
                ["tags"] = new JsonArray("实时字幕"),
                ["contexts"] = new JsonArray(sourceInfo.Context(text, meaning)),
            };
            var run = studySession;
            pending.Add(item.Id);
            PaintStudy(item);
            try
            {
                var response = await App.Engine.Send(new JsonObject
                {
                    ["type"] = "FLOWWORD_BOOK_SAVE", ["entry"] = entry, ["fillMissingMeaning"] = true,
                });
                if (run != studySession) return;
                if (response["ok"]?.GetValue<bool>() != true || response["entry"]?["id"]?.ToString() is not { Length: > 0 } id)
                {
                    StudyNotice("收藏失败");
                    App.Shell?.Notice(response["error"]?.ToString() ?? "这句未能收藏，请重试。", true);
                    return;
                }
                if (history.Contains(item.Id)) favorites[item.Id] = id;
                StudyNotice(meaning.Length == 0 ? "已存原句" : "已收藏");
                if (meaning.Length == 0 && item.Hint is "正在翻译" or "听写中" &&
                    response["entry"] is JsonObject written && string.IsNullOrWhiteSpace(written["translation"]?.ToString()))
                {
                    waitingMeaning = (item.Id, (JsonObject)written.DeepClone());
                    CheckLateTranslation();
                }
            }
            catch (Exception)
            {
                if (run == studySession) StudyNotice("收藏失败");
            }
            finally
            {
                if (run == studySession)
                {
                    pending.Remove(item.Id);
                    PaintStudy(history.Visible);
                }
            }
        }
    }
}
