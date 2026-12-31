using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using Windows.System;

namespace FlowWord.UI;

// 只由显式菜单或用户注册的热键呼出。离线词典命中时不发送网络请求。
internal sealed class MiniLookup : FloatWindow
{
    private static MiniLookup? instance;
    private readonly TextBox input = new() { PlaceholderText = "输入词句，回车查询", MaxLength = 2000, FontSize = 16 };
    private readonly TextBlock answer = Ui.Body2("");
    private readonly Button save;
    private readonly Button more;
    private readonly Grid root = new() { Padding = new Thickness(14) };
    private readonly DirectionPicker direction = new("native.miniDirection", "迷你查词", true);
    private CancellationTokenSource? request;
    private string result = "";
    private TextDirection pair;
    private string last = "";
    private int revision;
    private string EntryLanguage => pair.ChineseSource ? pair.Target : pair.Source;
    private bool CanSave => LookupMode.CanSaveMini(LearningLanguages.Known(EntryLanguage), last, result);

    private MiniLookup() : base("FloWord 迷你查词", false, true)
    {
        Ui.AutomationName(input, "迷你查词输入");
        answer.IsTextSelectionEnabled = true;
        answer.FontSize = 16;
        var lookup = Ui.Button("查询", "\uE721", () => _ = Submit(), accent: true);
        save = Ui.Button("收藏", "\uE734", () => _ = Save());
        more = Ui.Button("打开详情", click: () =>
        {
            var text = input.Text.Trim();
            if (text.Length == 0) return;
            Hide();
            App.Shell?.OpenLookup(text);
        });
        direction.Input = () => input.Text;
        direction.Changed += swap =>
        {
            var run = last.Length > 0;
            if (swap && result.Length > 0) input.Text = result;
            direction.Preview(input.Text);
            if (run) _ = Submit();
        };
        input.TextChanged += (_, _) =>
        {
            if (last != input.Text.Trim()) Clear();
            direction.Preview(input.Text);
            more.IsEnabled = !string.IsNullOrWhiteSpace(input.Text);
        };
        input.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Enter) return;
            e.Handled = true;
            if (!e.KeyStatus.WasKeyDown) _ = Submit();
        };
        root.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape && !direction.IsOpen) { e.Handled = true; Hide(); }
        };
        var top = Ui.WithAction(Ui.Strong("迷你查词", 16), Ui.IconButton("\uE711", "关闭迷你查词", Hide));
        var panel = Ui.Stack(8, top, direction.Root, Ui.WithAction(input, lookup),
            answer, Ui.Wrap(8, save, more));
        if (ShortcutHint.Offer("mini-lookup", Hide) is { } hint)
        {
            panel.Children.Add(hint);
            AppWindow.Changed += (_, e) => { if (e.DidVisibilityChange && !AppWindow.IsVisible) hint.Visibility = Visibility.Collapsed; };
        }
        root.Children.Add(new ScrollViewer { Content = panel, HorizontalScrollMode = ScrollMode.Disabled });
        Content = root;
        Clear();
    }

    public static void Toggle()
    {
        var window = instance ??= new MiniLookup();
        if (window.IsOpen) { window.Hide(); return; }
        var (_, area, scale) = Win32.CursorMonitor();
        int w = Math.Min((int)(470 * scale), area.Width), h = Math.Min((int)(295 * scale), area.Height);
        Theme.Apply(window.root);
        window.root.Background = Ui.Res("SolidBackgroundFillColorBaseBrush");
        window.ShowAt(new RectInt32(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 3, w, h));
        window.Activate();
        window.input.Focus(FocusState.Programmatic);
    }

    private void Clear()
    {
        revision++;
        request?.Cancel(); request = null;
        result = last = "";
        answer.Text = "优先使用本机词典 · Esc 收起";
        save.IsEnabled = false;
        save.Content = Ui.Text("收藏");
        more.IsEnabled = !string.IsNullOrWhiteSpace(input.Text);
    }

    public override void Hide()
    {
        Clear();
        input.Text = "";
        base.Hide();
    }

    private async Task Submit()
    {
        Clear();
        var text = last = input.Text.Trim();
        if (text.Length == 0) return;
        using var operation = request = new CancellationTokenSource();
        try
        {
            pair = direction.Value.Resolve(text);
            answer.Text = "查询中…";
            string value;
            if (pair.Source == pair.Target) throw new InvalidOperationException("请更换译文语言。");
            if (pair.Source == "en" && pair.ChineseTarget && WordLookup.Local(text, "en") is { } local)
                value = TextDirection.Chinese(local.FirstSense, pair.Target);
            else if (pair.ChineseSource && pair.Target == "en" &&
                     (await ChineseLookup.Find(text, operation.Token)).FirstOrDefault() is { } reverse)
                value = reverse.Word;
            else value = await pair.Translate(text, operation.Token);
            if (request != operation) return;
            result = answer.Text = value;
            save.IsEnabled = CanSave;
            if (value.Length > 2000) save.Content = Ui.Text("译文超过 2000 字，无法收藏");
        }
        catch (Exception error) { if (request == operation) answer.Text = error.Message; }
        finally { if (request == operation) request = null; }
    }

    private async Task Save()
    {
        if (!CanSave || !save.IsEnabled) return;
        var current = revision;
        var text = last;
        var original = !pair.ChineseSource;
        var term = original ? text : result;
        var entry = new JsonObject { ["kind"] = LookupMode.EntryKind(term),
            ["language"] = EntryLanguage, ["text"] = term, ["translation"] = original ? result : text };
        save.IsEnabled = false;
        var response = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_SAVE", ["entry"] = entry, ["fillMissingMeaning"] = true });
        if (current != revision) return;
        var ok = (bool?)response["ok"] == true;
        save.Content = Ui.Text(ok ? "已收藏" : "重试收藏"); save.IsEnabled = !ok;
    }
}
