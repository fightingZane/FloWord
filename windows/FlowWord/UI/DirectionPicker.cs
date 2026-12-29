using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI;

// 各入口保留独立选择。刷新显示和跳转历史时不触发网络请求。
internal sealed class DirectionPicker
{
    private readonly string key;
    private readonly ComboBox source = new(), target = new();
    private bool updating;
    public Grid Root { get; } = new() { ColumnSpacing = 8 };
    public TextDirection Value { get; private set; }
    public event Action<bool>? Changed;
    public bool IsOpen => source.IsDropDownOpen || target.IsDropDownOpen;

    public DirectionPicker(string key, string owner, bool compact = false)
    {
        this.key = key;
        Value = TextDirection.Read(key);
        var reverse = Ui.IconButton("\uE8AB", owner + "交换语言", Swap, 16);
        Root.ColumnDefinitions.Add(new ColumnDefinition());
        Root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Root.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(reverse, 1); Root.Children.Add(reverse);

        void Add(ComboBox list, int column, string title, string auto)
        {
            list.HorizontalAlignment = HorizontalAlignment.Stretch;
            list.MinWidth = 0;
            list.FontSize = compact ? 13 : 14;
            list.Items.Add(new ComboBoxItem { Content = auto, Tag = TextDirection.Auto });
            foreach (var (code, label) in TextDirection.Languages)
                list.Items.Add(new ComboBoxItem { Content = label, Tag = code });
            Ui.AutomationName(list, owner + title);
            ToolTipService.SetToolTip(list, title + " · " + auto);
            Grid.SetColumn(list, column); Root.Children.Add(list);
        }
        Add(source, 0, "原文语言", "自动识别");
        Add(target, 2, "译文语言", "自动选择译文");
        Set(Value);
        source.SelectionChanged += (_, _) => Select();
        target.SelectionChanged += (_, _) => Select();
    }

    public void Set(TextDirection direction)
    {
        updating = true;
        Value = direction;
        source.SelectedItem = source.Items.Cast<ComboBoxItem>().First(x => (string)x.Tag == direction.Source);
        target.SelectedItem = target.Items.Cast<ComboBoxItem>().First(x => (string)x.Tag == direction.Target);
        updating = false;
    }

    public void Preview(string text, string detected = TextDirection.Auto)
    {
        var selected = Value.Source == TextDirection.Auto && detected != TextDirection.Auto ? Value with { Source = detected } : Value;
        var pair = selected.Resolve(text);
        ((ComboBoxItem)source.Items[0]).Content = string.IsNullOrWhiteSpace(text) ? "自动识别" : "自动 · " + TextDirection.Name(pair.Source);
        ((ComboBoxItem)target.Items[0]).Content = "自动 · " + TextDirection.Name(pair.Target);
    }

    internal void TestSelection(string sourceCode, string targetCode)
    {
        Set(new TextDirection(TextDirection.Checked(sourceCode), TextDirection.Checked(targetCode)));
        Commit(false);
    }

    private void Select()
    {
        if (updating || source.SelectedItem is not ComboBoxItem a || target.SelectedItem is not ComboBoxItem b) return;
        var next = new TextDirection((string)a.Tag, (string)b.Tag);
        if (next == Value) return;
        Value = next;
        Commit(false);
    }

    public Func<string>? Input { get; set; }

    private void Swap()
    {
        var resolved = Value.Resolve(Input?.Invoke() ?? "");
        Set(new TextDirection(resolved.Target, resolved.Source));
        Commit(true);
    }

    private async void Commit(bool swap)
    {
        var snapshot = Value;
        Changed?.Invoke(swap);
        try { await App.Settings.Set(key, snapshot.ToJson()); }
        catch (Exception) { App.Shell?.Notice("未能保存语言选择，本次仍可使用。", true); }
    }
}
