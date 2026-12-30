using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace FlowWord.UI.Pages;

internal sealed partial class VideoPage
{
    private readonly CheckBox useMirror = new() { Content = "本次安装改用 HF-Mirror（第三方镜像）" };

    private FrameworkElement AudioOptions()
    {
        var chooser = new ComboBox { Width = 276, PlaceholderText = "系统默认输出" };
        Ui.AutomationName(chooser, "识别播放设备");
        var meter = new ProgressBar { Width = 140, Maximum = 100, VerticalAlignment = VerticalAlignment.Center };
        Ui.AutomationName(meter, "播放声音电平");
        var note = Ui.Body2("开始听写后才显示电平。");
        var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        tick.Tick += (_, _) =>
        {
            meter.Value = LiveCaptionMode.Active ? PlaybackAudio.Level : 0;
            var message = !LiveCaptionMode.Active ? "开始听写后才显示电平" :
                meter.Value > 0 ? "收到声音" : "等待声音";
            if (note.Text != message) note.Text = message;
        };
        bool updating = false;
        async Task Reload()
        {
            if (updating) return;
            updating = true;
            chooser.IsEnabled = false;
            try
            {
                var list = await Task.Run(PlaybackAudio.Outputs);
                chooser.Items.Clear();
                chooser.Items.Add(new ComboBoxItem { Tag = "", Content = "系统默认输出" });
                foreach (var item in list) chooser.Items.Add(new ComboBoxItem { Tag = item.Id, Content = item.Name });
                var active = PlaybackAudio.Selected;
                if (active.Length > 0 && !list.Any(x => x.Id == active))
                    chooser.Items.Add(new ComboBoxItem { Tag = active, Content = "所选设备已断开，请重选" });
                chooser.SelectedItem = chooser.Items.Cast<ComboBoxItem>().First(x => (string)x.Tag == active);
            }
            catch (Exception) { App.Shell?.Notice("未能读取输出设备，请检查音频设置后刷新。", true); }
            finally { updating = false; chooser.IsEnabled = true; }
        }
        chooser.SelectionChanged += async (_, _) =>
        {
            if (updating || chooser.SelectedItem is not ComboBoxItem { Tag: string id } || id == PlaybackAudio.Selected) return;
            chooser.IsEnabled = false;
            try { await PlaybackAudio.Select(id); }
            catch (Exception) { App.Shell?.Notice("设备没有切换，请重试。", true); await Reload(); }
            finally { chooser.IsEnabled = true; }
        };
        var import = Ui.Button("导入本地模型", "\uE8B7", () => _ = ImportSpeechModel());
        var body = Ui.Stack(10, Ui.Wrap(6, chooser, Ui.IconButton("\uE72C", "刷新播放设备", () => _ = Reload(), 14)),
            Ui.Wrap(10, meter, note), Ui.Caption("只列出扬声器、耳机等播放设备。手选设备断开后不会切到其他设备。"),
            Ui.Wrap(12, import, Ui.Caption(SpeechModel.FileName + " · 59.7 MB")),
            useMirror, Ui.Caption("只在点击安装时下载。无论使用哪个来源，都需通过相同的完整性校验。"));
        var fold = Ui.Fold("声音来源与本地模型", body);
        fold.Expanding += (_, _) => { tick.Start(); _ = Reload(); };
        fold.Collapsed += (_, _) => tick.Stop();
        fold.Unloaded += (_, _) => tick.Stop();
        fold.Loaded += (_, _) => { if (fold.IsExpanded) { tick.Start(); _ = Reload(); } };
        return fold;
    }

    private async Task ImportSpeechModel()
    {
        if (installing is not null) return;
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".bin");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, App.ShellHandle);
            var file = await picker.PickSingleFileAsync();
            if (file is null || installing is not null) return;
            await SpeechModel.Import(file.Path);
            RefreshStatus();
            App.Shell?.Notice("模型校验通过，已可本地听写。", false);
        }
        catch (Exception) { App.Shell?.Notice("导入失败，请选择完整的多语言 ggml-base-q5_1.bin。原有模型未替换。", true); }
    }
}
