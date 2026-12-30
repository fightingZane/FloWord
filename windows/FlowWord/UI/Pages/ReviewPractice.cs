using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI.Pages;

internal sealed partial class ReviewPage
{
    private int checkedAttempts;

    // 每道题只在进入下一条时结算一次。自由练习保留出错的原句，定期复习尽量换一个语境。
    private void MarkForPractice(bool alternate)
    {
        var card = (JsonObject)cards[index].DeepClone();
        if (card["examples"] is JsonArray { Count: > 1 } examples)
        {
            var position = (exampleIndex + (alternate ? 1 : 0)) % examples.Count;
            var chosen = examples[position]!;
            examples.RemoveAt(position);
            examples.Insert(0, chosen);
        }
        missed.Add(card);
    }

    private void PracticeSummary()
    {
        var actions = Ui.Wrap(8, Ui.Button("再练一次", "\uE72C", () => RestartPractice(false), accent: missed.Count == 0),
            Ui.Button("今日复习", "\uE8EE", () => App.Shell?.OpenToday()),
            Ui.Button("单词本", "\uE8F1", () => App.Shell?.Open("wordbook")));
        var summary = Ui.Stack(12, Ui.Subtitle($"练习完成，共 {cards.Count} 条"));
        if (checkedAttempts > 0)
        {
            var correct = checkedAttempts - missed.Count;
            summary.Children.Add(Ui.Strong($"核对 {checkedAttempts} 条    ·    答对 {correct} 条", 17));
        }
        summary.Children.Add(Ui.Body2("这次练习没有改动评分和下次复习时间。"));
        summary.Children.Add(actions);
        stage.Children.Add(Ui.FeatureCard(summary));
        OfferMistakes();
        Motion.Enter(stage.Children.Cast<UIElement>());
    }

    private void OfferMistakes()
    {
        if (missed.Count == 0) return;
        var terms = string.Join(" · ", missed.Select(card => card["entry"]?["text"]?.ToString()));
        var label = Ui.Text(terms, 14, null, Ui.Secondary);
        label.MaxLines = 2;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        ToolTipService.SetToolTip(label, terms);
        var retry = Ui.Button("再练错题", "\uE72C", () => RestartPractice(true), accent: true);
        var hint = practice ? "只练答错或跳过的题，保留原句。" : "包括答错、重来和困难的词句，再练不评分。";
        stage.Children.Add(Ui.Card(Ui.WithAction(Ui.Stack(4, Ui.Strong($"值得再练的 {missed.Count} 条"), label, Ui.Caption(hint)), retry)));
    }

    private void RestartPractice(bool mistakesOnly)
    {
        if (busy || index < cards.Count || (mistakesOnly && missed.Count == 0)) return;
        if (mistakesOnly)
        {
            cards.Clear();
            cards.AddRange(missed);
            if (!practice) choices.IsChecked = false;
        }
        missed.Clear();
        checkedAttempts = index = exampleIndex = 0;
        practice = true;
        feedback = "";
        ResetAnswer();
        Show();
    }
}
