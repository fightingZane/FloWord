using FlowWord.Core;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Windows.UI.Core;

namespace FlowWord.UI.Pages;

// 快捷键两种入口共用同一套确认、冲突提示与保存逻辑。
internal static class ShortcutEditor
{
    public static FrameworkElement Create(string action)
    {
        var name = HotkeyManager.Name(action);
        var fallback = HotkeyManager.Actions.First(item => item.Action == action).Fallback;
        var box = new TextBox { IsReadOnly = true, Width = 146, TextAlignment = TextAlignment.Center, MinWidth = 0 };
        Ui.AutomationName(box, "快捷键 " + action);
        var busy = false;
        var more = Ui.IconButton("\uE70F", "自定义" + name, () => { }, 15);
        var tools = Ui.Row(6, box, more);
        more.Click += async (_, _) => await Customize();

        void Refresh()
        {
            box.Text = Hotkeys.Label(App.Hotkeys.Shortcut(action));
            ToolTipService.SetToolTip(box, $"{box.Text} · 点击后按键录制，Esc 退出");
        }

        void Record(string shortcut) => _ = Save(shortcut);
        void StopRecording()
        {
            if (App.Hotkeys.Recorder == Record) App.Hotkeys.Recorder = null;
        }
        async Task Save(string shortcut)
        {
            if (busy || !box.IsLoaded) return;
            busy = true;
            try
            {
                var chosen = shortcut.Length == 0 ? "" : Hotkeys.Normalize(shortcut);
                if (Hotkeys.NeedsConsent(chosen) && (!App.Hotkeys.IsBound(action) || chosen != App.Hotkeys.Shortcut(action)))
                {
                    var tip = new ContentDialog
                    {
                        XamlRoot = tools.XamlRoot, Title = "将 " + Hotkeys.Label(chosen) + " 设为全局快捷键？",
                        Content = Ui.Text($"在其他应用中按下这个键也会触发“{name}”，可能影响输入或原来的操作。可在这里随时停用。"),
                        PrimaryButtonText = "仍然使用", CloseButtonText = "取消", DefaultButton = ContentDialogButton.Close,
                        RequestedTheme = Theme.Requested,
                    };
                    if (await tip.ShowAsync() != ContentDialogResult.Primary) return;
                }
                if (chosen.Length == 0) await App.Hotkeys.Disable(action);
                else await App.Hotkeys.Change(action, chosen, confirmed: true);
                App.Shell?.Notice(chosen.Length == 0 ? $"已停用“{name}”快捷键" : $"{name}　{Hotkeys.Label(chosen)}", false);
            }
            catch (Exception ex) { App.Shell?.Notice(ex.Message, true); }
            finally
            {
                busy = false;
                Refresh();
                if (box.IsLoaded && box.FocusState != FocusState.Unfocused) more.Focus(FocusState.Programmatic);
            }
        }

        async Task Customize()
        {
            if (busy || tools.XamlRoot is null) return;
            var text = new TextBox
            {
                Text = App.Hotkeys.Shortcut(action).Length == 0 ? "" : box.Text,
                PlaceholderText = "F1、Shift + Z、Ctrl + Alt + K…", MaxLength = 100,
                IsSpellCheckEnabled = false, IsTextPredictionEnabled = false,
            };
            Ui.AutomationName(text, "自定义按键名称");
            var picks = Ui.Wrap(5);
            foreach (var key in new[] { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11" })
            {
                var button = Ui.Button(key, null, () => text.Text = key);
                button.Padding = new Thickness(10, 5, 10, 5);
                button.Margin = new Thickness(0, 0, 5, 0);
                Ui.AutomationName(button, "选择 " + key);
                picks.Children.Add(button);
            }
            var reset = Ui.Link("恢复默认　" + Hotkeys.Label(fallback), () => text.Text = fallback.Length == 0 ? "" : Hotkeys.Label(fallback));
            Ui.AutomationName(reset, "恢复默认快捷键");
            var hint = Ui.Body2("");
            var dialog = new ContentDialog
            {
                XamlRoot = tools.XamlRoot, RequestedTheme = Theme.Requested, Title = name,
                Content = Ui.Stack(10, Ui.Strong("选择单键", 14), picks, Ui.Strong("或输入按键名称", 14), text, hint, reset),
                PrimaryButtonText = "应用快捷键", SecondaryButtonText = "停用", CloseButtonText = "取消",
            };
            void Validate()
            {
                var ok = Hotkeys.TryParse(text.Text, out var mods, out var key);
                dialog.IsPrimaryButtonEnabled = ok;
                hint.Text = !ok ? "输入一个主键，可以加 Ctrl、Alt、Shift 或 Win。" :
                    Hotkeys.NeedsConsent(text.Text) ? "这个键会影响其他应用的输入，应用前将再次确认。" :
                    (mods & Win32.MOD_WIN) != 0 || key == 0x7B ? "部分 Windows 组合键和 F12 可能被系统保留。" :
                    "也可以输入 Space、Tab、Esc、PageDown 或 Num1。";
            }
            text.TextChanged += (_, _) => Validate();
            Validate();
            busy = true;
            ContentDialogResult result;
            try { result = await dialog.ShowAsync(); }
            finally { busy = false; }
            if (result == ContentDialogResult.Primary) await Save(text.Text);
            else if (result == ContentDialogResult.Secondary) await Save("");
        }

        Refresh();
        box.Loaded += (_, _) => { Refresh(); App.Hotkeys.Changed += Refresh; };
        box.Unloaded += (_, _) => { StopRecording(); App.Hotkeys.Changed -= Refresh; };
        box.GotFocus += (_, _) => App.Hotkeys.Recorder = Record;
        box.LostFocus += (_, _) => StopRecording();
        box.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == VirtualKey.Tab) return;
            args.Handled = true;
            if (args.KeyStatus.WasKeyDown || busy || Hotkeys.IsModifier((uint)args.Key)) return;
            if (args.Key == VirtualKey.Escape) { more.Focus(FocusState.Programmatic); return; }
            bool Down(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);
            uint modifiers = 0;
            if (Down(VirtualKey.Control)) modifiers |= Win32.MOD_CONTROL;
            if (Down(VirtualKey.Menu)) modifiers |= Win32.MOD_ALT;
            if (Down(VirtualKey.Shift)) modifiers |= Win32.MOD_SHIFT;
            if (Down(VirtualKey.LeftWindows) || Down(VirtualKey.RightWindows)) modifiers |= Win32.MOD_WIN;
            var shortcut = Hotkeys.Format(modifiers, (uint)args.Key);
            if (shortcut.Length > 0) Record(shortcut);
            else App.Shell?.Notice("暂不识别这个键，请点右侧按钮选择。", true);
        };
        return tools;
    }
}
