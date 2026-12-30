using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;

namespace FlowWord.UI.Pages;

internal sealed partial class WordbookPage
{
    private static Border Chip(string label, int tone)
    {
        bool highContrast = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
        var dark = Theme.EffectiveDark;
        var ink = tone switch
        {
            1 => dark ? "#9CE7C6" : "#095E47",
            2 => dark ? "#DFCBFF" : "#62349D",
            _ => dark ? "#BCD9FF" : "#134F91",
        };
        var text = Ui.Text(label, 12, FontWeights.SemiBold, highContrast ? null : Theme.Paint(ink));
        text.MaxLines = 1;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        var chip = new Border
        {
            Child = text, Padding = new Thickness(9, 3, 9, 3), CornerRadius = new CornerRadius(15), MaxWidth = 215,
            Background = highContrast ? Ui.Subtle : Theme.Paint(ink, dark ? (byte)34 : (byte)20),
            BorderThickness = new Thickness(highContrast ? 1 : 0), BorderBrush = Ui.CardStroke
        };
        ToolTipService.SetToolTip(chip, label);
        return chip;
    }

    private static StackPanel ReadingFields(JsonObject entry, WordbookDrafts.Fields fields, Action edit)
    {
        var chips = new List<FrameworkElement> { Chip(LearningLanguages.Find(fields.Language).Name, 0) };
        var state = fields.Status switch { "mastered" => "已掌握", "learning" => "学习中", _ => "新收藏" };
        chips.Add(Chip(state, 1));
        if (fields.Part is { Length: > 0 } and not "未分类") chips.Add(Chip(fields.Part, 0));
        foreach (var key in new[] { "tags", "examTags" })
            if (entry[key] is JsonArray tags)
                foreach (var tag in tags.OfType<JsonValue>().Select(value => value.ToString()).Where(value => value.Length > 0))
                    chips.Add(Chip(tag, key == "tags" ? 2 : 1));
        var body = Ui.Stack(10, Ui.Wrap(5, chips.ToArray()));
        var meaning = fields.Meaning;
        bool local = false;
        if (string.IsNullOrWhiteSpace(meaning) && WordLookup.Local(entry["text"]!.ToString(), fields.Language) is { } definition)
        {
            local = true;
            meaning = definition.FirstSense;
        }
        if (string.IsNullOrWhiteSpace(meaning)) body.Children.Add(Ui.Link("补充释义", edit));
        else
        {
            var gloss = Ui.Text(meaning, 18, FontWeights.SemiBold);
            gloss.IsTextSelectionEnabled = true;
            gloss.LineHeight = 29;
            gloss.DoubleTapped += (_, args) => { args.Handled = true; edit(); };
            ToolTipService.SetToolTip(gloss, "双击编辑释义");
            body.Children.Add(gloss);
            if (local) body.Children.Add(Ui.Caption("本机词典参考义 · 尚未写入词本"));
        }
        return body;
    }

    private static TextBlock ExampleLine(string sentence, string term, int? at)
    {
        var line = Ui.Text(sentence, 16);
        line.IsTextSelectionEnabled = true;
        line.LineHeight = 26;
        if (string.IsNullOrWhiteSpace(term) || term.Length >= sentence.Length) return line;
        var start = at ?? sentence.IndexOf(term, StringComparison.OrdinalIgnoreCase);
        if (start < 0 || start > sentence.Length - term.Length ||
            !sentence.AsSpan(start, term.Length).Equals(term.AsSpan(), StringComparison.OrdinalIgnoreCase)) return line;
        line.Text = "";
        line.Inlines.Add(new Run { Text = sentence[..start] });
        line.Inlines.Add(new Run { Text = sentence.Substring(start,term.Length), FontWeight = FontWeights.Bold, Foreground = Ui.Accent });
        line.Inlines.Add(new Run { Text = sentence[(start+term.Length)..] });
        return line;
    }
}
