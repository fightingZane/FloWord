using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI.Pages;

internal sealed partial class SettingsPage
{
    private readonly Expander guide;
    private string configuredEndpoint = "";
    private bool hasSavedKey;
    private int providerRevision;

    private Expander ProviderGuide()
    {
        var grid = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i < 4; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        void Choice(string id, string glyph, string title, string text)
        {
            var button = new Button
            {
                Content = Ui.Stack(5, Ui.Row(8, Ui.Icon(glyph, 15, Ui.Accent), Ui.Strong(title, 15)), Ui.Body2(text)),
                Padding = new Thickness(14, 11, 14, 11),
                VerticalAlignment = VerticalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(10)
            };
            Ui.AutomationName(button, title);
            button.Click += async (_, _) => await ChooseProvider(id);
            grid.Children.Add(button);
        }
        Choice("mymemory", "\uE8C1", "先试译一句", "MyMemory · 无需密钥，有用量限制。发送原文，仅提供参考译文。");
        Choice("deepseek", "\uE945", "需要语境讲解", "DeepSeek · 自备 API Key，按用量计费。可翻译、讲解、追问。");
        Choice("ollama", "\uE770", "在本机处理", "Ollama · 需先安装并启动本地服务，填入已下载的本地模型名。");
        Choice("codex-cli", "\uE756", "已在用 Codex", "通过已登录的 Codex CLI 接入，需 Node.js，使用账户额度。");
        void Layout(double width)
        {
            var narrow = width < 535;
            for (var i = 0; i < grid.Children.Count; i++)
            {
                var item = (FrameworkElement)grid.Children[i];
                Grid.SetRow(item, narrow ? i : i / 2);
                Grid.SetColumn(item, narrow ? 0 : i % 2);
                Grid.SetColumnSpan(item, narrow ? 2 : 1);
            }
        }
        Layout(0);
        grid.SizeChanged += (_, e) => Layout(e.NewSize.Width);
        return Ui.Fold("按用途选择翻译方式", Ui.Stack(10, grid,
            Ui.Caption("点选只填写下方配置。保存非关闭选项后将启用翻译。保持离线仍可查英语词典、识别文字和复习。")));
    }

    private async Task ChooseProvider(string choice)
    {
        providerRevision++;
        var mode = choice is "deepseek" or "ollama" ? "cloud" : choice;
        providerMode.SelectedItem = providerMode.Items.OfType<ComboBoxItem>().First(item => (string)item.Tag == mode);
        apiKey.Password = "";
        protocol.SelectedIndex = 0;
        UpdateProviderFields();
        switch (choice)
        {
            case "mymemory":
                endpoint.Text = "https://api.mymemory.translated.net/get";
                model.Text = "";
                prefetch.IsOn = false;
                providerStatus.Text = "无需 API Key。点「保存」启用参考机译，不支持 AI 讲解。";
                break;
            case "deepseek":
                await Preset("deepseek");
                apiKey.PlaceholderText = hasSavedKey && configuredEndpoint == endpoint.Text ? "保留当前密钥" : "粘贴 DeepSeek API Key";
                break;
            case "ollama":
                endpoint.Text = Ollama;
                model.PlaceholderText = "例如 qwen3:4b";
                model.Text = "";
                UpdateLocalModel();
                break;
            case "codex-cli":
                providerStatus.Text = "请先登录 Codex，点「启动本机桥接」后再保存。";
                break;
        }
        guide.IsExpanded = false;
        DispatcherQueue.TryEnqueue(() => { if (modelSection.IsLoaded) modelSection.StartBringIntoView(); });
    }
}
