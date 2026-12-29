using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace FlowWord.UI.Pages;

internal sealed class CaptionCorrections
{
    private readonly TextBox heard = new() { PlaceholderText = "听写出来的词", MaxLength = SpeechCorrections.MaxLength };
    private readonly TextBox wanted = new() { PlaceholderText = "正确写法", MaxLength = SpeechCorrections.MaxLength };
    private readonly StackPanel list = Ui.Stack(6);
    private bool saving;
    private readonly TextBlock hint = Ui.Caption("");
    public Border Root { get; }

    public CaptionCorrections()
    {
        Ui.AutomationName(heard,"听写出来的词");
        Ui.AutomationName(wanted,"正确写法");
        var form = new Grid { ColumnSpacing = 8 };
        form.ColumnDefinitions.Add(new ColumnDefinition());
        form.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
        form.ColumnDefinitions.Add(new ColumnDefinition());
        var arrow = Ui.Icon("\uE72A",14);
        Grid.SetColumn(arrow,1);
        Grid.SetColumn(wanted,2);
        form.Children.Add(heard); form.Children.Add(arrow); form.Children.Add(wanted);
        heard.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) { e.Handled = true; wanted.Focus(FocusState.Keyboard); } };
        wanted.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) { e.Handled = true; _ = Save(); } };
        var add = Ui.Button("保存纠错", "\uE73E", () => _ = Save(), accent:true);
        var close = Ui.IconButton("\uE711","关闭字幕纠错",Toggle);
        Root = Ui.Card(Ui.Stack(9, Ui.WithAction(Ui.Strong("字幕纠错",16),close),
            Ui.Body2("从下一条听写起，先按你的写法改词再翻译。仅保存在本机，不改字幕文件。"),
            Ui.WithAction(form,add), hint, new ScrollViewer { Content=list,MaxHeight=218,HorizontalScrollMode=ScrollMode.Disabled }),16);
        Root.Visibility=Visibility.Collapsed;
    }

    public void Toggle()
    {
        bool open = Root.Visibility != Visibility.Visible;
        Root.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (!open) return;
        Refresh();
        Root.DispatcherQueue.TryEnqueue(() => heard.Focus(FocusState.Programmatic));
    }

    private async Task Save(SpeechCorrections.Rule? remove = null)
    {
        if (saving) return;
        var dictionary = new SpeechCorrections(App.Settings.Get(SpeechCorrections.Key));
        if (remove is not null) dictionary.Remove(remove);
        else if (!dictionary.TryAdd(heard.Text,wanted.Text))
        {
            hint.Text = "请填写两个不同的词。最多保留 64 条，再次输入同一听写词可更新。";
            return;
        }
        saving = true;
        heard.IsEnabled = wanted.IsEnabled = false;
        try
        {
            await App.Settings.Set(SpeechCorrections.Key,dictionary.Serialize());
            if (remove is null) heard.Text = wanted.Text = "";
            Refresh();
        }
        catch (Exception) { hint.Text = "未能保存，请重试。"; }
        finally { saving = false; heard.IsEnabled = wanted.IsEnabled = true; }
    }

    private void Refresh()
    {
        list.Children.Clear();
        var rules = new SpeechCorrections(App.Settings.Get(SpeechCorrections.Key)).Rules;
        hint.Text = rules.Count == 0 ? "适合姓名、缩写和专业术语。输入完整词，避免误改其他内容。" : $"已保存 {rules.Count} 条 · 点击词组可修改";
        foreach (var rule in rules)
        {
            var label = rule.Heard + "  →  " + rule.Wanted;
            var edit=Ui.Link(label,() => { heard.Text = rule.Heard; wanted.Text = rule.Wanted; wanted.Focus(FocusState.Programmatic); wanted.SelectAll(); });
            Ui.AutomationName(edit, "修改纠错 " + rule.Heard);
            var remove = Ui.IconButton("\uE74D","移除纠错 " + rule.Heard, () => _ = Save(rule),14);
            list.Children.Add(Ui.WithAction(edit, remove));
        }
    }
}
