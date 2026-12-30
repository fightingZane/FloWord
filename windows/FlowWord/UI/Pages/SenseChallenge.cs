using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace FlowWord.UI.Pages;

// 轻量的一词多义练习。打开、答题和切句都在本机，只有点收藏时才写入词本。
internal sealed class SenseChallenge
{
    private sealed record Question(string Term, string Before, string After, string Meaning, string Other,
        string Third, string Translation, string Role)
    {
        public string Sentence => Before + Term + After;
    }

    private static readonly Question[] Samples =
    [
        new("bank", "We sat on the river ", " and watched the boats.", "河岸", "银行", "存钱",
            "我们坐在河岸上看船。", "名词。river 修饰 bank，整个短语作介词 on 的宾语。"),
        new("bank", "I went to the ", " to deposit a check.", "银行", "河岸", "存放",
            "我去银行存了一张支票。", "名词。deposit a check 指存支票，这里说的是金融机构。"),
        new("book", "Could you ", " a table for two?", "预订", "书本", "记录册",
            "你能预订一张两人桌吗？", "动词。could 后用原形，book a table 就是预订餐桌。"),
        new("book", "I could not put the ", " down.", "书", "预订", "记账",
            "这本书让我爱不释手。", "名词，作 put down 的宾语。定冠词 the 提示后面是名词。"),
        new("light", "This backpack is surprisingly ", ".", "轻的", "光线", "点燃",
            "这个背包出乎意料地轻。", "形容词，作表语，描述背包的重量。"),
        new("light", "Could you turn off the ", "?", "灯", "轻的", "点燃",
            "能把灯关掉吗？", "名词，作 turn off 的宾语，指可以关掉的灯。"),
        new("run", "Can this laptop ", " the new software?", "运行", "跑步", "流淌",
            "这台笔记本电脑能运行新软件吗？", "动词。宾语是 software，所以这里说的是运行程序。"),
        new("run", "We ", " along the beach every morning.", "跑步", "经营", "运行程序",
            "我们每天早晨沿着海边跑步。", "动词，作谓语。along the beach 说明运动的路线。"),
        new("charge", "I need to ", " my phone.", "充电", "收费", "指控",
            "我需要给手机充电。", "动词，位于不定式 to 之后。宾语 my phone 提示了具体用法。"),
        new("charge", "Is there a delivery ", "?", "费用", "电荷", "冲锋",
            "需要支付配送费吗？", "名词。delivery 修饰 charge，指配送这项服务的收费。"),
    ];

    private const string Key = "native.home.challenge";
    private readonly StackPanel body = Ui.Stack(10);
    private readonly Border card;
    private string state = App.Settings.Text(Key) ?? "open";
    public bool Hidden => state == "hidden";
    public void Show() => ChangeVisibility("open");

    private async void ChangeVisibility(string value)
    {
        state = value;
        Draw();
        try { await App.Settings.Set(Key, JsonValue.Create(value)); }
        catch (Exception) { App.Shell?.Notice("本次显示已更新，偏好保存失败。", true); }
    }
    private readonly HashSet<int> saved = new();
    private int index, streak;
    private bool answered, saving;
    private string? result;

    public SenseChallenge(int first = 0)
    {
        card = Ui.Card(body, 16);
        card.Loaded += (_, _) =>
        {
            var current = App.Settings.Text(Key) ?? "open";
            if (state != current) { state = current; Draw(); }
        };
        index = first % Samples.Length;
        Draw();
    }

    public Border Element() => card;

    private void Draw()
    {
        var q = Samples[index];
        body.Children.Clear();
        card.Visibility = Hidden ? Visibility.Collapsed : Visibility.Visible;
        if (Hidden) return;
        var folded = state == "folded";
        var fold = Ui.IconButton(folded ? "\uE70D" : "\uE70E", folded ? "展开猜猜词义" : "收起猜猜词义",
            () => ChangeVisibility(folded ? "open" : "folded"), 13);
        var hide = Ui.IconButton("\uE711", "隐藏猜猜词义，可在首页更多中恢复", () =>
        {
            ChangeVisibility("hidden");
            App.Shell?.Notice("已隐藏猜猜词义，可在首页「更多」中恢复。", false);
        }, 13);
        if (folded)
        {
            body.Children.Add(Ui.WithAction(Ui.Strong("猜猜词义", 15), Ui.Row(3, fold, hide)));
            return;
        }
        var subtitle = Ui.Text(streak > 0 ? $"连对 {streak} 题" : "一词两用", 13, FontWeights.SemiBold, Ui.Accent);
        var next = Ui.Link(answered ? "下一句 →" : "换一句", () =>
        {
            if (saving) return;
            index = (index + 1) % Samples.Length;
            answered = false; result = null;
            Draw();
            if (Motion.Enabled) Motion.Enter(body.Children.Cast<UIElement>(), 5, 16, 140);
        });
        Ui.AutomationName(next, "挑战换一句");
        body.Children.Add(Ui.WithAction(Ui.Row(8, Ui.Icon("\uE7C1", 16, Ui.Accent), Ui.Strong("猜猜词义", 16), subtitle), Ui.Row(4, next, fold, hide)));

        var sentence = Ui.Text("", 19);
        sentence.LineHeight = 30;
        sentence.Inlines.Add(new Run { Text = q.Before });
        var focus = new Hyperlink { Foreground = Ui.Accent, FontWeight = FontWeights.Bold };
        focus.Inlines.Add(new Run { Text = q.Term });
        Ui.AutomationName(focus, "查看示例词 " + q.Term);
        focus.Click += (_, _) => Check(null);
        sentence.Inlines.Add(focus);
        sentence.Inlines.Add(new Run { Text = q.After });
        body.Children.Add(Ui.WithAction(sentence, LearningViews.SpeakButton(q.Sentence, "en")));
        if (!answered)
        {
            var choices = new Grid { ColumnSpacing = 8 };
            var alternatives = new List<string> { q.Other, q.Third };
            alternatives.Insert((index * 2 + 1) % 3, q.Meaning);
            foreach (var label in alternatives)
            {
                var button = Ui.Button(label, null, () => Check(label));
                button.MinHeight = 46;
                button.BorderBrush = Ui.CardStroke;
                button.BorderThickness = new Thickness(1);
                button.Background = Ui.CardFill;
                button.FontWeight = FontWeights.SemiBold;
                button.CornerRadius = new CornerRadius(10);
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                Ui.AutomationName(button, "挑战选项 " + label);
                Grid.SetColumn(button, choices.ColumnDefinitions.Count);
                choices.ColumnDefinitions.Add(new ColumnDefinition());
                choices.Children.Add(button);
            }
            body.Children.Add(choices);
            body.Children.Add(Ui.Caption("选一个意思，或点亮色单词看用法。"));
        }
        else
        {
            var title = result is null ? "本句义" : result == q.Meaning ? "答对了" : "这里是";
            var target = Ui.Text($"{title}  ·  {q.Meaning}", 17, FontWeights.SemiBold, Ui.Accent);
            var keep = Ui.Button(saved.Contains(index) ? "已收藏" : "带句收藏", saved.Contains(index) ? "\uE735" : "\uE734");
            Ui.AutomationName(keep, saved.Contains(index) ? "挑战已收藏" : "收藏挑战词和原句");
            keep.IsEnabled = !saved.Contains(index);
            keep.Click += async (_, _) =>
            {
                if (saving) return;
                saving = true;
                keep.IsEnabled = next.IsEnabled = false;
                try
                {
                    var origin = new DesktopLearningSource("FloWord", "一词两用", "selection");
                    var response = await App.Engine.Send(new JsonObject
                    {
                        ["type"] = "FLOWWORD_BOOK_SAVE", ["fillMissingMeaning"] = true,
                        ["entry"] = new JsonObject
                        {
                            ["kind"] = "word", ["language"] = "en", ["text"] = q.Term, ["translation"] = q.Meaning,
                            ["partOfSpeech"] = "未分类", ["tags"] = new JsonArray("一词两用"),
                            ["contexts"] = new JsonArray(origin.Context(q.Sentence, q.Translation)),
                        },
                    });
                    if ((bool?)response["ok"] == true) { saved.Add(index); Draw(); }
                    else App.Shell?.Notice(response["error"]?.ToString() ?? "没有保存成功，请重试。", true);
                }
                finally { next.IsEnabled = keep.IsEnabled = true; saving = false; }
            };
            body.Children.Add(Ui.WithAction(target, keep));
            body.Children.Add(Ui.Stack(4, Ui.Text(q.Translation), Ui.Body2(q.Role)));
            if (result == q.Meaning && Motion.Enabled) target.DispatcherQueue.TryEnqueue(() => { if (target.IsLoaded) Motion.Pop(target); });
        }

        void Check(string? choice)
        {
            if (answered) return;
            answered = true; result = choice;
            streak = choice == q.Meaning ? streak + 1 : 0;
            Draw();
        }
    }
}
