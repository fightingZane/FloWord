using FlowWord.Core;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace FlowWord.UI.Pages;

internal sealed partial class SettingsPage
{
    private static Expander BackupPanel()
    {
        var state = Ui.Body2("");
        var now = Ui.Button("立即备份");
        now.Click += async (_, _) => { await BookBackup.Check(true); Refresh(); };
        void Refresh()
        {
            var config = BookBackup.Config;
            state.Text = BookBackup.Mode switch
            {
                "remind" => "30 天没有导出时提醒一次",
                "auto" => "滚动备份 · " + config["folder"] +
                    ((long?)config["automaticAt"] is > 0 ? "\n上次备份 " + DateTimeOffset.FromUnixTimeMilliseconds((long)config["automaticAt"]!).LocalDateTime.ToString("g") : ""),
                _ => "未开启自动备份",
            };
            now.IsEnabled = BookBackup.Mode == "auto";
        }
        async Task Change(string mode)
        {
            try
            {
                string? path = null;
                if (mode == "auto")
                {
                    var picker = new FolderPicker();
                    picker.FileTypeFilter.Add("*");
                    WinRT.Interop.InitializeWithWindow.Initialize(picker, App.ShellHandle);
                    path = (await picker.PickSingleFolderAsync())?.Path;
                    if (string.IsNullOrWhiteSpace(path)) return;
                }
                await BookBackup.Configure(mode,path);
                if (mode == "auto") await BookBackup.Check(true);
            }
            catch (Exception) { App.Shell?.Notice("无法更改备份设置。", true); }
            Refresh();
        }
        var body = Ui.Stack(10, state, Ui.Caption("选定目录后立即备份。之后在启动或词本变化时检查，自动备份每天最多一次，轮换 5 份。包含收藏与来源，若选择同步盘，文件会由该服务同步。关闭不会删掉已有文件。"),
            Ui.Wrap(8, Ui.Button("仅提醒", click: () => _ = Change("remind")),
                Ui.Button("选目录并开启滚动备份", click: () => _ = Change("auto")), now,
                Ui.Button("关闭", click: () => _ = Change("off"))));
        var panel = Ui.Fold("备份提醒与滚动备份", body);
        panel.Expanding += (_, _) => Refresh();
        return panel;
    }
}
