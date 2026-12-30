using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI.Pages;

// 未提交的答案只跟随主窗口中的这轮卡片，既不写入设置，也不进入查词历史。
internal sealed partial class ReviewPage
{
    private TextBox? answerField;
    private bool resumeError;
    internal bool InProgress => index < cards.Count;
    internal bool IsPractice => practice;
    private string ModeLabel => Dictating ? "原句听写" : Filling ? "句中填空" : HasOptions ? "语境选择" : "原句回想";
    internal string ProgressLabel => $"上次练到第 {index + 1} / {cards.Count} 条  ·  {ModeLabel}";
    internal double Progress => (double)index / Math.Max(1, cards.Count);

    internal void RefreshTheme()
    {
        if (!busy && !resumeError && cards.Count > 0) Show();
    }
    internal bool IsDemo => InProgress && cards[index]["demo"]?.GetValue<bool>() == true;

    private void ResetAnswer()
    {
        answerField = null;
        typed = "";
        picked = null;
        revealed = usedHint = dictationCorrect = false;
    }

    private void BindAnswer(TextBox input)
    {
        answerField = input;
        input.Text = typed;
        input.TextChanged += (_, _) =>
        {
            if (answerField == input && !revealed) typed = input.Text;
        };
        input.DispatcherQueue.TryEnqueue(() =>
        {
            if (answerField != input || !input.IsLoaded || revealed) return;
            if (!MainWindow.NoActivateTest) input.Focus(FocusState.Programmatic);
            input.Select(input.Text.Length, 0);
        });
    }

    public override void Shown(object? parameter)
    {
        if (parameter is PracticeTarget target) _ = Start(target);
        else if (!busy && !InProgress) _ = Start();
        else if (!busy) _ = Resume();
    }

    // 保留原顺序、已完成统计和错题。查询用的是本轮的具体 ID，不能因切页把新收藏插进正在做的题。
    private async Task Resume()
    {
        if (!InProgress || busy) return;
        if (IsDemo) { Show(); return; }
        var revision = ++generation;
        resumeError = false;
        busy = true;
        StopReading();
        stage.IsHitTestVisible = false;
        var active = cards[index];
        var sentence = Example?["sentence"]?.ToString();
        try
        {
            var ids = cards.Skip(index).Select(Id).ToArray();
            var result = await RefreshCards(ids);
            if (revision != generation) return;
            if (result["ok"]?.GetValue<bool>() != true || result["cards"] is not JsonArray fresh)
            {
                ShowResumeError(result["error"]?.ToString());
                return;
            }

            var byId = fresh.OfType<JsonObject>().ToDictionary(Id);
            var changed = false;
            for (var i = cards.Count - 1; i >= index; i--)
            {
                var previous = cards[i];
                var original = previous["entry"]!;
                if (!byId.TryGetValue(Id(previous), out var updated) || (!practice &&
                    (updated["entry"]?["status"]?.ToString() == "mastered" ||
                     !JsonNode.DeepEquals(original["review"], updated["entry"]?["review"]))))
                {
                    cards.RemoveAt(i);
                    changed = true;
                    continue;
                }
                // 干扰项可能会随机打乱。内容未改变时保留原题、答案和已经选中的选项。
                if (JsonNode.DeepEquals(original, updated["entry"]) &&
                    JsonNode.DeepEquals(previous["contexts"], updated["contexts"])) continue;
                cards[i] = updated;
                changed = true;
            }
            if (revision != generation) return;
            if (index < cards.Count && !ReferenceEquals(active, cards[index]))
            {
                var sameEntry = Id(cards[index]) == Id(active);
                var sameLine = sameEntry && sentence is not null
                    ? Examples.ToList().FindIndex(x => x?["sentence"]?.ToString() == sentence) : -1;
                exampleIndex = Math.Max(0, sameLine);
                if (!sameEntry || (sentence is not null && sameLine < 0) || choices.IsChecked == true ||
                    (sentence is null && Example is not null)) ResetAnswer();
            }
            if (changed) feedback = "本轮已同步词本改动。";
            busy = false;
            Show();
        }
        finally
        {
            if (revision == generation) { busy = false; stage.IsHitTestVisible = true; }
        }
    }

    private static string Id(JsonObject card) => card["entry"]!["id"]!.ToString();

    private static async Task<JsonObject> RefreshCards(string[] ids)
    {
        static Task<JsonObject> Read(string[] items) => App.Engine.Send(new JsonObject
        {
            ["type"] = "DESKTOP_REVIEW_CARDS",
            ["practiceIds"] = new JsonArray(items.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray()),
        });
        var result = await Read(ids);
        if (result["ok"]?.GetValue<bool>() == true) return result;

        // 删除一条时引擎会拒绝整批精确查询。只在这种情况下查明哪些词条仍在，不能把读失败当作删除。
        var remaining = new List<string>();
        foreach (var id in ids)
        {
            var row = await App.Engine.Send(new JsonObject { ["type"] = "DESKTOP_BOOK_ENTRY", ["id"] = id });
            if (row["ok"]?.GetValue<bool>() != true) return result;
            if (row["entry"] is JsonObject) remaining.Add(id);
        }
        if (remaining.Count == ids.Length) return result;
        if (remaining.Count == 0) return new JsonObject { ["ok"] = true, ["cards"] = new JsonArray() };
        return await Read(remaining.ToArray());
    }

    private void ShowResumeError(string? message)
    {
        resumeError = true;
        listen.IsEnabled = fill.IsEnabled = choices.IsEnabled = false;
        counter.Text = "未能确认本轮词条，进度已保留。";
        stage.Children.Clear();
        stage.Children.Add(Ui.Card(Ui.Stack(12, Ui.Body2(message ?? "请稍后重试。"),
            Ui.Button("继续本轮", "\uE72C", () => _ = Resume(), accent: true))));
    }
}
