using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI;

// 单独占一行，切页、刷新和复制提示不会替换撤销操作。
internal sealed class DeletionBar : Grid
{
    private readonly DeletionHistory history = new();
    private readonly TextBlock label = Ui.Text("");
    private readonly Button undo, dismiss;
    private readonly DispatcherTimer expiry = new();

    internal DeletionBar()
    {
        Visibility = Visibility.Collapsed;
        Margin = new Thickness(36, 8, 36, 0);
        undo = Ui.Button("撤销", "\uE7A7", Restore);
        dismiss = Ui.IconButton("\uE711", "关闭这条删除提示", () =>
        {
            if (history.Current is { } current) history.Remove(current);
            Render();
        }, 13);
        expiry.Tick += (_, _) => Render();
        Children.Add(Ui.Card(Ui.WithAction(label, Ui.Row(6, undo, dismiss)), 10));
    }

    internal void Offer(string token, int count)
    {
        history.Add(token, count, DateTimeOffset.UtcNow);
        Render();
    }

    private void Render()
    {
        expiry.Stop();
        var now = DateTimeOffset.UtcNow;
        history.Expire(now);
        if (history.Current is not { } current) { Visibility = Visibility.Collapsed; return; }
        label.Text = $"已删除 {current.Count} 条" + (history.Count > 1 ? $" · 共 {history.Count} 次删除可逐次撤销" : "");
        Visibility = Visibility.Visible;
        expiry.Interval = current.Expires - now;
        expiry.Start();
    }

    private async void Restore()
    {
        if (!undo.IsEnabled) return;
        Render();
        if (history.Current is not { } current) return;
        undo.IsEnabled = dismiss.IsEnabled = false;
        try
        {
            var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_UNDO", ["token"] = current.Token });
            if (result["ok"]?.GetValue<bool>() == true)
            {
                history.Remove(current);
                App.Shell?.Notice($"已恢复 {current.Count} 条", false);
            }
            else App.Shell?.Notice(result["error"]?.ToString() ?? "撤销失败，请重试。", true);
        }
        catch (Exception) { App.Shell?.Notice("撤销未完成，请重试。", true); }
        finally { undo.IsEnabled = dismiss.IsEnabled = true; Render(); }
    }
}
