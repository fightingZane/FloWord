using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace FlowWord.UI.Pages;

// 首页与查词页共用输入体验。输入预览只读本机词典，回车或点击查找才会提交查询。
internal sealed class LookupInput
{
    private readonly TextBox input = new()
    {
        PlaceholderText = "输入单词、短语或整句",
        FontSize = 17, MinHeight = 42, MaxHeight = 130, Padding = new Thickness(12, 8, 12, 8),
        AcceptsReturn = false, TextWrapping = TextWrapping.Wrap,
    };
    private readonly TextBlock preview = Ui.Body2("");
    private readonly Button go;
    private readonly Action<string> onSubmit;
    private int revision;
    private string submitted = "";
    public StackPanel Root { get; }
    public bool Empty => string.IsNullOrWhiteSpace(input.Text);
    public string Text => input.Text;

    public void RestoreDraft(string text)
    {
        submitted = "";
        input.Text = text;
        input.Focus(FocusState.Programmatic);
        input.Select(text.Length, 0);
    }
    public event Action? Edited;

    public LookupInput(string label, Action<string> submit)
    {
        onSubmit = submit;
        Ui.AutomationName(input, label);
        ToolTipService.SetToolTip(input, "Ctrl + K 聚焦输入框，回车查找，Esc 清空");
        go = Ui.Button("查找", "\uE721", Submit, accent: true);
        go.MinHeight = 42;
        go.IsEnabled = false;
        preview.Visibility = Visibility.Collapsed;
        preview.MaxLines = 2;
        preview.TextTrimming = TextTrimming.CharacterEllipsis;
        Root = Ui.Stack(6, Ui.WithAction(input, go, 8), preview);
        input.TextChanged += (_, _) => OnChanged();
        input.KeyDown += (_, args) =>
        {
            if (args.Key == VirtualKey.Enter) { args.Handled = true; if (!args.KeyStatus.WasKeyDown) Submit(); }
            else if (args.Key == VirtualKey.Escape && input.Text.Length > 0) { args.Handled = true; input.Text = ""; }
        };
    }

    public void FocusInput()
    {
        input.Focus(FocusState.Programmatic);
        input.SelectAll();
    }

    public void SetText(string text)
    {
        revision++;
        submitted = text;
        input.Text = text;
        go.IsEnabled = text.Length > 0;
        preview.Visibility = Visibility.Collapsed;
    }

    private void Submit()
    {
        var text = Regex.Replace(input.Text, @"\s+", " ").Trim();
        if (text.Length == 0) { FocusInput(); return; }
        SetText(text);
        onSubmit(text);
    }

    private async void OnChanged()
    {
        var current = ++revision;
        var value = input.Text.Trim();
        go.IsEnabled = value.Length > 0;
        preview.Visibility = Visibility.Collapsed;
        if (value.Length > 0 && value == submitted) return;
        submitted = "";
        Edited?.Invoke();
        if (value.Length is < 2 or > 80) return;
        await Task.Delay(140);
        if (current != revision || !input.IsLoaded || WordLookup.Local(value) is not { } result) return;
        preview.Text = $"{result.Word}   ·   {result.FirstSense}";
        preview.Visibility = Visibility.Visible;
    }
}

// 查词页只保留一处输入。外部查询重新自动判别，页内操作保留用户手选模式。
internal sealed class LookupPage : AppPage
{
    private readonly LookupInput field;
    private readonly ComboBox mode = new() { MinWidth = 116, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly StackPanel results = Ui.Stack(12);
    private readonly ScrollViewer scroll;
    private readonly List<(string Text, int Mode)> recent = new();
    private readonly Button history, older, newer;
    private int position = -1;
    private (string Text, int Mode)? unsent;
    private int version;
    private SentenceView? sentence;
    internal sealed record LocalSentence(string Text);

    public LookupPage()
    {
        field = new LookupInput("查词或翻译输入", text => Run(text));
        field.Edited += () =>
        {
            position = -1;
            unsent = null;
            UpdateArrows();
            if (results.Children.Count > 0) ClearResults();
            if (field.Empty) EmptyState();
        };
        mode.Items.Add("自动识别"); mode.Items.Add("查词"); mode.Items.Add("翻译整句"); mode.SelectedIndex = 0;
        Ui.AutomationName(mode, "查询模式");
        history = Ui.Button("本次查询", "\uE81C");
        history.IsEnabled = false;
        ToolTipService.SetToolTip(history, "仅保留本次打开应用后的最近 8 次查询");
        older = BrowseButton("\uE72B", "上一条查询", VirtualKey.Left, 1);
        newer = BrowseButton("\uE72A", "下一条查询", VirtualKey.Right, -1);
        UpdateArrows();
        var heading = Ui.Title("查词与翻译");
        var tools = Ui.Row(5, older, newer, history, mode);
        var title = Ui.WithAction(heading, tools);
        title.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        title.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        title.SizeChanged += (_, e) =>
        {
            var narrow = e.NewSize.Width < 520;
            Grid.SetColumnSpan(heading, narrow ? 2 : 1);
            Grid.SetColumn(tools, narrow ? 0 : 1);
            Grid.SetColumnSpan(tools, narrow ? 2 : 1);
            Grid.SetRow(tools, narrow ? 1 : 0);
            title.RowSpacing = narrow ? 8 : 0;
        };
        scroll = Ui.PageScroll(Ui.Stack(18, title, field.Root, results), 820);
        Content = scroll;
        EmptyState();
    }

    private Button BrowseButton(string icon, string label, VirtualKey key, int step)
    {
        var button = Ui.IconButton(icon, label, () => BrowseTo(position + step), 15);
        var shortcut = key == VirtualKey.Left ? "Alt + ←" : "Alt + →";
        ToolTipService.SetToolTip(button, label + "　" + shortcut);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAcceleratorKey(button, shortcut);
        button.KeyboardAccelerators.Add(new KeyboardAccelerator { Key = key, Modifiers = VirtualKeyModifiers.Menu });
        return button;
    }

    private void UpdateArrows()
    {
        older.IsEnabled = position + 1 < recent.Count;
        newer.IsEnabled = position > 0 || position == 0 && unsent.HasValue;
    }

    // 历史菜单和方向键共用一个游标，切换时不把未提交的输入写进查询记录。
    private void BrowseTo(int next)
    {
        if (next < 0)
        {
            if (unsent is not { } draft) return;
            position = -1;
            unsent = null;
            mode.SelectedIndex = draft.Mode;
            ClearResults();
            field.RestoreDraft(draft.Text);
            UpdateArrows();
            return;
        }
        if (next >= recent.Count) return;
        if (position < 0) unsent = (field.Text, mode.SelectedIndex);
        position = next;
        var item = recent[position];
        mode.SelectedIndex = item.Mode;
        Run(item.Text, remember: false);
        UpdateArrows();
    }

    public void FocusInput() => field.FocusInput();

    public override void Shown(object? parameter)
    {
        if (parameter is LocalSentence local)
        {
            mode.SelectedIndex = 2;
            Run(local.Text, false);
        }
        else if (parameter is string text && !string.IsNullOrWhiteSpace(text))
        {
            mode.SelectedIndex = 0;
            Run(Regex.Replace(text, @"\s+", " ").Trim());
        }
        else DispatcherQueue.TryEnqueue(FocusInput);
    }

    private void EmptyState()
    {
        var capture = Ui.Button("开始框选", "\uE7A8", () => _ = App.Capture.Start(hideMain: true));
        var paste = Ui.Button("翻译剪贴板", "\uE8C8", () => _ = ClipboardTools.Translate());
        results.Children.Add(Ui.Card(Ui.Stack(10, Ui.Strong("从屏幕或剪贴板取词", 16),
            Ui.Body2("输入时可预览本机词典释义。查整句时，点单词就能查看词义。"),
            Ui.Wrap(8, capture, paste)), 20));
    }

    private void ClearResults()
    {
        version++;
        sentence?.Cancel();
        sentence = null;
        results.Children.Clear();
        scroll.ChangeView(null, 0, null, true);
    }

    private void Run(string text, bool translate = true, bool remember = true)
    {
        ClearResults();
        field.SetText(text);
        var current = version;
        if (text.Length > 2000)
        {
            results.Children.Add(Ui.Body2("内容超过 2,000 个字符，请分成几段再查。原文已保留。"));
            return;
        }
        if (remember)
        {
            unsent = null;
            if (translate) Remember(text, mode.SelectedIndex);
            else { position = -1; UpdateArrows(); }
        }
        var isSentence = mode.SelectedIndex == 2 || (mode.SelectedIndex != 1 &&
            (text.Split(' ').Length > 4 || Regex.IsMatch(text, "[.!?。！？][\"'”’)]?$")));
        if (isSentence)
        {
            // 共用划词卡的取消、离线和重试逻辑，保存时只读成功译文，绝不从提示文字回填词本
            sentence = new SentenceView { Tag = "查词与翻译", LookupSentence = true, FontSize = 21, Caption = "点击原文中的单词查义" };
            results.Children.Add(Ui.Card(Ui.Stack(18, sentence.Body, sentence.Footer), 22));
            sentence.SetText(text, translate);
        }
        else
        {
            if (WordInSentence.Split(text, Core.LearningLanguages.Forced ?? Core.LearningLanguages.Primary).Count > 1)
            {
                sentence = new SentenceView { Tag = "查词与翻译", LookupSentence = true, PhraseHeading = true };
                sentence.SetText(text, false);
            }
            results.Children.Add(LearningViews.WordDetails(text, Save, () => current == version, phraseHeading: sentence?.Body));
            if (AskPresets.IsTerm(text)) results.Children.Add(AskCard.Inline(text));
        }
        Motion.Enter(results.Children.Cast<UIElement>(), 8, 28, 180);
    }

    private void Remember(string text, int selectedMode)
    {
        recent.RemoveAll(item => item.Text == text && item.Mode == selectedMode);
        recent.Insert(0, (text, selectedMode));
        position = 0;
        UpdateArrows();
        if (recent.Count > 8) recent.RemoveAt(8);
        var menu = new MenuFlyout();
        var resume = new MenuFlyoutItem { Text = "回到未提交的输入", Visibility = Visibility.Collapsed };
        resume.Click += (_, _) => BrowseTo(-1);
        menu.Opening += (_, _) => resume.Visibility = unsent is { Text.Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        menu.Items.Add(resume);
        foreach (var item in recent)
        {
            var option = new MenuFlyoutItem { Text = item.Text.Length > 42 ? item.Text[..42] + "…" : item.Text };
            Ui.AutomationName(option, "历史查询 " + option.Text);
            option.Click += (_, _) =>
            {
                var index = recent.IndexOf(item);
                if (index >= 0) BrowseTo(index);
            };
            menu.Items.Add(option);
        }
        menu.Items.Add(new MenuFlyoutSeparator());
        var clear = new MenuFlyoutItem { Text = "清空本次查询" };
        clear.Click += (_, _) =>
        {
            if (unsent is { Text.Length: > 0 }) BrowseTo(-1);
            recent.Clear(); position = -1; unsent = null;
            UpdateArrows(); history.Flyout = null; history.IsEnabled = false;
        };
        menu.Items.Add(clear);
        history.Flyout = menu;
        history.IsEnabled = true;
    }

    private static async Task<bool> Save(string text, string meaning, string kind, string language)
    {
        var entry = new JsonObject
        {
            ["kind"] = kind, ["text"] = text, ["lemma"] = text, ["language"] = language,
            ["translation"] = meaning, ["partOfSpeech"] = "未分类", ["contexts"] = new JsonArray(),
        };
        var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_SAVE", ["entry"] = entry, ["fillMissingMeaning"] = true });
        var ok = result["ok"]?.GetValue<bool>() == true;
        if (!ok) App.Shell?.Notice(result["error"]?.ToString() ?? "收藏失败，请重试", true);
        return ok;
    }
}
