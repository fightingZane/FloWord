using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI.Pages;

internal sealed partial class SettingsPage
{
    private const string Ollama = "http://127.0.0.1:11434/v1/chat/completions";

    private void UpdateLocalModel()
    {
        var local = endpoint.Text.Trim() == Ollama;
        apiKey.Visibility = local ? Visibility.Collapsed : Visibility.Visible;
        protocol.IsEnabled = !local;
        if (local)
        {
            apiKey.Password = "";
            protocol.SelectedIndex = 0;
            providerStatus.Text = "填写本地已安装的模型名，无需 API Key。仅访问本机 Ollama。";
        }
    }

    private FrameworkElement ProviderPresets()
    {
        var others = Ui.Button("更多预设", "\uE70D");
        var menu = new MenuFlyout();
        foreach (var (name, url, suggested) in new[]
        {
            ("Gemini", "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", "gemini-helium"),
            ("通义千问", "https://dashscope.aliyuncs.com/compatible-mode/v1/chat/completions", "qwen-plus"),
            ("智谱 GLM", "https://open.bigmodel.cn/api/paas/v4/chat/completions", "glm-5.4"),
            ("Kimi", "https://api.moonshot.cn/v1/chat/completions", "kimi-k3.1-pro"),
            ("本机 Ollama", Ollama, "qwen3:4b"),
        })
        {
            var choice = new MenuFlyoutItem { Text = name };
            choice.Click += (_, _) =>
            {
                apiKey.Password = "";
                apiKey.PlaceholderText = "粘贴此服务对应的 API Key";
                endpoint.Text = url;
                model.Text = suggested;
                protocol.SelectedIndex = 0;
                providerStatus.Text = "已填入 " + name + " 示例。请核对可用模型和服务地址，保存后生效。";
                UpdateLocalModel();
            };
            menu.Items.Add(choice);
        }
        others.Flyout = menu;
        return Ui.Wrap(8, Ui.Button("填入 DeepSeek 预设", null, () => _ = Preset("deepseek")),
            Ui.Button("填入 OpenAI 预设", null, () => _ = Preset("openai")), others);
    }

    private Expander UsagePanel()
    {
        var text = Ui.Body2("");
        int revision = 0;
        async Task Load(bool clear)
        {
            var current = ++revision;
            var value = await App.Engine.Send(new JsonObject { ["type"] = "DESKTOP_USAGE", ["clear"] = clear });
            if (current != revision) return;
            if (value["rows"] is not JsonArray rows) { text.Text = "暂时无法读取统计"; return; }
            if (clear) LiveTranslation.ResetHitCount();
            var list = rows.OfType<JsonObject>().ToArray();
            long Sum(string field) => list.Sum(row => (long?)row[field] ?? 0);
            long sent = Sum("sent"), errors = Sum("failed");
            var ratio = sent > 0 ? $"{100d * errors / sent:F1}%" : "—";
            var duration = sent > 0 ? $"{Sum("totalMs") / sent} ms" : "—";
            text.Text = $"累计发出 {sent} 次  ·  成功 {Sum("success")}  ·  取消 {Sum("cancelled")}\n" +
                $"失败 {errors} 次  ·  失败率 {ratio}  ·  平均耗时 {duration}\n" +
                $"本次运行互译缓存命中 {value["hits"]} 次，字幕预译和重播复用 {LiveTranslation.HitCount} 次";
        }
        var clear = Ui.Button("清空统计");
        var confirm = new Flyout();
        confirm.Content = Ui.Stack(6, Ui.Caption("只清除请求计数，保留词本和缓存。"),
            Ui.Button("确认清空", click: () => { confirm.Hide(); _ = Load(true); }));
        clear.Flyout = confirm;
        var panel = Ui.Fold("请求统计", Ui.Stack(9, text, Ui.Caption("按服务聚合，不存正文、地址和密钥。"),
            Ui.Row(8, Ui.Button("刷新统计", click: () => _ = Load(false)), clear)));
        panel.Expanding += (_, _) => _ = Load(false);
        return panel;
    }
}
