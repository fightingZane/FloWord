using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace FlowWord.UI.Pages;

internal sealed partial class WordbookPage
{
    private bool exportingScope;
    private JsonObject CurrentQuery(int start, int limit)
    {
        var query = new JsonObject { ["search"] = search.Text.Trim(), ["kind"] = Value(kind), ["status"] = Value(status),
            ["tag"] = Value(tag), ["sort"] = Value(sort), ["offset"] = start, ["limit"] = limit };
        if (Value(source) is { Length: > 0 } sourceId) query["sourceId"] = sourceId;
        if (language.Length > 0) query["language"] = language;
        if (language.Length == 0 && MultiLanguage) query["groupByLanguage"] = true;
        return query;
    }

    private async Task ExportScope(bool all, bool anki)
    {
        if (exportingScope || saving) return;
        exportingScope = true;
        exportAnki.IsEnabled = false;
        try
        {
            var items = new List<JsonObject>();
            var seen = new HashSet<string>();
            var query = all ? new JsonObject { ["limit"] = 100 } : CurrentQuery(0, 100);
            int? count = null;
            do
            {
                query["offset"] = items.Count;
                var response = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_QUERY", ["query"] = query.DeepClone() });
                if (!IsLoaded) return;
                if (response["ok"]?.GetValue<bool>() != true || response["entries"] is not JsonArray rows ||
                    (int?)response["total"] is not { } totalCount) throw new InvalidOperationException("读取词本失败，请重试。");
                count ??= totalCount;
                if (count != totalCount || (items.Count < count && rows.Count == 0)) throw new InvalidOperationException("导出期间词本发生变化，请重试。");
                foreach (var item in rows)
                {
                    if (item is not JsonObject row || !seen.Add(row["id"]!.ToString())) throw new InvalidOperationException("列表顺序已变化，请重试。");
                    items.Add(row);
                }
            } while (items.Count < count);
            if (items.Count == 0) { App.Shell?.Notice("没有符合条件的词条。", false); return; }
            if (HasUnfinished(seen)) return;
            if (anki)
            {
                var confirm = new ContentDialog
                {
                    XamlRoot = XamlRoot, Title = $"将 {items.Count} 条收藏发送到 Anki？",
                    Content = Ui.Body2((all ? "全部收藏" : "当前筛选结果") + "，包含对应原句及可用的收藏图片。已有卡片会按词条标识更新。"),
                    PrimaryButtonText = "确认发送", CloseButtonText = "取消", DefaultButton = ContentDialogButton.Close
                };
                if (await confirm.ShowAsync() == ContentDialogResult.Primary) await SendAnki(items.ToArray());
            }
            else await ExportCsv(items.ToArray());
        }
        catch (Exception ex) { App.Shell?.Notice("导出未完成，" + ex.Message, true); }
        finally { exportingScope = false; exportAnki.IsEnabled = true; }
    }

    private async void WordbookKeys(object sender, KeyRoutedEventArgs e)
    {
        if (e.Handled || e.KeyStatus.WasKeyDown || saving) return;
        bool Down(VirtualKey k) => Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(k)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (Down(VirtualKey.Menu) || Down(VirtualKey.Shift)) return;
        var ctrl = Down(VirtualKey.Control);
        if (ctrl && e.Key == VirtualKey.F)
        {
            e.Handled = true;
            if (compact && inspecting) { inspecting = false; updatePanes(); }
            search.Focus(FocusState.Programmatic); search.SelectAll();
            return;
        }
        var focused = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
        if (!ctrl && e.Key == VirtualKey.Escape)
        {
            if (compact && inspecting) { inspecting = false; updatePanes(); list.Focus(FocusState.Programmatic); }
            else if (search.Text.Length > 0 && (focused == search || focused is not TextBox)) search.Text = "";
            else return;
            e.Handled = true;
            return;
        }
        // 仅当词条列表有焦点时才接管全选和删除。编辑框、搜索框保留原生键盘行为。
        while (focused is not null && focused != list)
        {
            if (focused is TextBox or ComboBox) return;
            focused = VisualTreeHelper.GetParent(focused);
        }
        if (focused != list) return;
        if (ctrl && e.Key == VirtualKey.A)
        {
            e.Handled = true;
            guarding = true;
            try
            {
                list.SelectedItems.Clear();
                foreach (var row in list.Items.OfType<ListViewItem>().Where(i => i.Tag is string))
                    list.SelectedItems.Add(row);
            }
            finally { guarding = false; }
            ShowDetail();
        }
        else if (!ctrl && e.Key == VirtualKey.Delete && list.SelectedItems.Count > 0 && !e.KeyStatus.WasKeyDown)
        {
            e.Handled = true;
            if (list.SelectedItems.Count == 1 && Selected is { } item) await Delete(item);
            else await DeleteSelected();
        }
    }
}
