using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI;

internal static class ShortcutHint
{
    private static readonly HashSet<string> seen = [];

    internal static FrameworkElement? Offer(string action, Action? hide = null)
    {
        if (TestHooks.Enabled || App.Hotkeys.IsBound(action) || !seen.Add(action)) return null;
        var link = Ui.Link("可绑定全局快捷键 →", () =>
        {
            hide?.Invoke();
            App.Shell?.Open("settings", "hotkeys:" + action);
        });
        link.FontSize = 12;
        link.HorizontalAlignment = HorizontalAlignment.Left;
        Ui.AutomationName(link, "绑定" + HotkeyManager.Name(action) + "全局快捷键");
        return link;
    }
}
