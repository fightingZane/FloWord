using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace FlowWord.UI.Pages;

internal sealed partial class ReviewPage
{
    private sealed record ReviewAction(int Position, string Id, long Version, int Grade, int Missed,
        int Example, string Typed, int? Choice, bool Hint, string Mode);
    private sealed record CurrentAnswer(string Id, string? Sentence, string Mode, string Text, bool Hint, bool Revealed, int? Picked);
    private CurrentAnswer? pendingAnswer;
    private ReviewAction? lastChange;
    private readonly HyperlinkButton undoLink;
    private int mastered;
    private string Mode => listen.IsChecked == true ? "listen" : fill.IsChecked == true ? "fill" : choices.IsChecked == true ? "choices" : "recall";

    private void SetMode(string? mode)
    {
        listen.IsChecked = mode == "listen";
        fill.IsChecked = mode == "fill";
        choices.IsChecked = mode == "choices";
    }

    private async Task RememberMode()
    {
        try { await App.Settings.Set("native.practiceMode", JsonValue.Create(Mode)); }
        catch (Exception) { App.Shell?.Notice("练习模式本次可用，未能保存偏好。", true); }
    }

    private string Interval(int number)
    {
        if (cards[index]["intervals"]?[number] is not JsonValue item || !item.TryGetValue<double>(out var duration))
            return "稍后";
        var span = TimeSpan.FromMilliseconds(duration);
        if (span.TotalMinutes < 60) return $"{Math.Max(1, Math.Round(span.TotalMinutes))} 分钟";
        if (span.TotalHours < 24) return $"{Math.Round(span.TotalHours)} 小时";
        return $"{Math.Round(span.TotalDays)} 天";
    }

    private async Task Remaining(TextBlock label)
    {
        var marked = mastered;
        var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_REVIEW_SUMMARY" });
        var count = result["count"]?.GetValue<int>();
        var extra = marked > 0 ? $"本轮掌握 {marked} 条 · " : "";
        label.Text = extra + (count is null ? "暂时无法读取余量" : count == 0 ? "今天到期的词句已复习完" :
            $"当前还有 {count}{((bool?)result["capped"] == true ? "+" : "")} 条到期");
    }

    private async Task UndoLast()
    {
        if (lastChange is not { } action || busy || practice || resumeError) return;
        var current = generation;
        busy = true;
        undoLink.IsEnabled = false;
        var result = await App.Engine.Send(new JsonObject
        {
            ["type"] = "DESKTOP_REVIEW_UNDO", ["id"] = action.Id, ["version"] = action.Version,
        });
        if (current != generation) return;
        busy = false;
        if (result["ok"]?.GetValue<bool>() != true)
        {
            undoLink.IsEnabled = true;
            App.Shell?.Notice(result["error"]?.ToString() ?? "撤销未完成", true);
            return;
        }
        pendingAnswer = index < cards.Count ? new CurrentAnswer(Id(cards[index]), Example?["sentence"]?.ToString(),
            Mode, typed, usedHint, revealed, picked) : null;
        lastChange = null;
        index = action.Position;
        cards[index]["entry"]!["updatedAt"] = result["version"]!.DeepClone();
        if (missed.Count > action.Missed) missed.RemoveRange(action.Missed, missed.Count - action.Missed);
        if (action.Grade < 0) mastered--; else totals[action.Grade]--;
        SetMode(action.Mode);
        exampleIndex = action.Example;
        typed = action.Typed;
        picked = action.Choice;
        usedHint = action.Hint;
        revealed = true;
        feedback = "已撤销，原来的复习计划已恢复。";
        Show();
    }

    // 用户可能把 Ctrl+R 分给了全局剪贴板翻译。只绑定没有被全局动作占用的组合。
    private static VirtualKey ReplayKey()
    {
        return (VirtualKey)StudyPolicy.ReplayLetter(App.Hotkeys.Current.Values);
    }

    private Button ReadingButton(string text, string language)
    {
        var button = LearningViews.SpeakButton(text, language);
        var key = ReplayKey();
        if (Filling && !revealed || HasOptions && !revealed && Quiz?["type"]?.ToString() == "cloze")
            Ui.AutomationName(button, "听原句");
        if (key == VirtualKey.None) return button;
        foreach (var slow in new[] { false, true })
        {
            var shortcut = new KeyboardAccelerator
            {
                Key = key, Modifiers = VirtualKeyModifiers.Control | (slow ? VirtualKeyModifiers.Shift : VirtualKeyModifiers.None)
            };
            shortcut.Invoked += (_, e) =>
            {
                e.Handled = true;
                if (IsLoaded && text.Length is > 0 and <= 1500) listeningRequest = Speech.ReadForPractice(text, language, slow);
            };
            button.KeyboardAccelerators.Add(shortcut);
        }
        ToolTipService.SetToolTip(button, $"朗读原句 · Ctrl + {key}，加 Shift 慢读");
        return button;
    }
}
