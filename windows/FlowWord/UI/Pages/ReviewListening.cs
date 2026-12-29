using FlowWord.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Automation;
using Windows.System;

namespace FlowWord.UI.Pages;

internal sealed partial class ReviewPage
{
    private readonly ToggleButton listen = new() { Content = "原句听写" };
    private int listeningRequest;
    private bool dictationCorrect, usedHint;

    private string ListeningText => Example?["sentence"]?.ToString() ??
        (cards[index]["entry"]?["kind"]?.ToString() == "sentence" ? cards[index]["entry"]!["text"]!.ToString() : "");
    private bool CanDictate => index < cards.Count && ListeningText.Length is > 0 and <= 1500;
    private bool Dictating => listen.IsChecked == true && CanDictate;

    private void StopReading()
    {
        Speech.StopPractice(listeningRequest);
        listeningRequest = 0;
    }

    private void ListeningQuestion(string language)
    {
        var original = ListeningText;
        var input = new TextBox
        {
            PlaceholderText = "把听到的句子写下来，回车核对",
            MinHeight = 72, MaxHeight = 150, MaxLength = 2000, FontSize = 17, TextWrapping = TextWrapping.Wrap,
            IsSpellCheckEnabled = false, IsTextPredictionEnabled = false,
        };
        Ui.AutomationName(input, "听写原句输入");
        var hint = Ui.Text("", 17, FontWeights.SemiBold, Ui.Accent);
        hint.Visibility = Visibility.Collapsed;
        usedHint = false;
        var prompt = Ui.Subtitle("先听一遍，再写下原句");
        void Play(bool slow)
        {
            listeningRequest = Speech.ReadForPractice(original, language, slow);
            input.Focus(FocusState.Programmatic);
        }
        var normal = Ui.Button("听原句", "\uE768", () => Play(false), accent: true);
        var slower = Ui.Button("慢速重听", "\uE72C", () => Play(true));
        void BindReplay(Button button, bool slow)
        {
            var shortcut = slow ? "Ctrl + Shift + R" : "Ctrl + R";
            var modifiers = slow ? VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift : VirtualKeyModifiers.Control;
            button.KeyboardAccelerators.Add(new KeyboardAccelerator { Key = VirtualKey.R, Modifiers = modifiers });
            AutomationProperties.SetAcceleratorKey(button, shortcut);
            ToolTipService.SetToolTip(button, (slow ? "慢速重听" : "听原句") + "　" + shortcut);
        }
        BindReplay(normal, false);
        BindReplay(slower, true);
        var guide = Ui.Link("首字母提示", () =>
        {
            hint.Text = Dictation.Hint(original);
            hint.Visibility = Visibility.Visible;
            usedHint = true;
            input.Focus(FocusState.Programmatic);
        });
        var controls = Ui.Wrap(8, normal, slower, guide);
        var voice = Speech.Resolve(original, language);
        if (!voice.HasVoice)
        {
            normal.IsEnabled = slower.IsEnabled = false;
            controls.Children.Add(Ui.Link("打开语音设置", () => _ = Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:speech"))));
            prompt.Text = $"没有可用的{LearningLanguages.Find(language).Name}语音，可切回原句回想";
        }
        var panel = Ui.Stack(12, prompt, controls, hint, Ui.Caption(voice.HasVoice ? "Ctrl + R 重听，Ctrl + Shift + R 慢速。核对时忽略大小写、标点和多余空格。" : "安装对应的 Windows 语音后可听写。"));
        if (Examples.Count > 1) panel.Children.Add(Ui.Link($"换一句  {exampleIndex + 1} / {Examples.Count}", NextExample));
        stage.Children.Add(Ui.FeatureCard(panel));
        stage.Children.Add(input);
        var submit = Ui.Button("核对听写", "\uE73E", () => { typed = input.Text.Trim(); Reveal(); }, accent: true);
        submit.MinHeight = 40;
        input.KeyDown += (_, args) =>
        {
            if (args.Key != VirtualKey.Enter) return;
            args.Handled = true;
            if (!args.KeyStatus.WasKeyDown) { typed = input.Text.Trim(); Reveal(); }
        };
        stage.Children.Add(Ui.Wrap(10, submit, Ui.Link("查看原句", () => { typed = ""; Reveal(); })));
        input.DispatcherQueue.TryEnqueue(() => { if (input.IsLoaded && !revealed) input.Focus(FocusState.Programmatic); });
    }

    private void RenderDictationResult(StackPanel face)
    {
        var result = Dictation.Compare(ListeningText, typed);
        dictationCorrect = result.Correct;
        if (typed.Length == 0) { face.Children.Add(Ui.Body2("已显示原句，可以再听一次对照。")); return; }
        if (result.Correct)
        {
            face.Children.Add(Ui.Text(usedHint ? "借助提示写对了" : "听写正确", 16, FontWeights.SemiBold, Ui.Accent));
            return;
        }
        face.Children.Add(Ui.Body2("你写的是    " + typed));
        if (result.Missing.Count > 0)
            face.Children.Add(Ui.Text("对照原句再听    " + string.Join(" · ", result.Missing.Select(word => word.Value)), 16, FontWeights.SemiBold, Ui.Critical));
        if (result.Extra.Count > 0)
            face.Children.Add(Ui.Body2("多写或写错    " + string.Join(" · ", result.Extra)));
    }
}
