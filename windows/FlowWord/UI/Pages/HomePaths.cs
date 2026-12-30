using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI.Pages;

internal sealed partial class HomePage
{
    // 不代用户连接播放设备、上传文件、安装扩展或切换服务。
    private static FrameworkElement Paths()
    {
        Button Route(string icon, string title, string hint, string page, string? target = null)
        {
            var link = Ui.Button(title, icon, () => App.Shell?.Open(page, target));
            link.Style = (Style)Application.Current.Resources["SubtleButtonStyle"];
            link.Padding = new Thickness(8, 5, 8, 5);
            ToolTipService.SetToolTip(link, hint);
            return link;
        }
        return Ui.Wrap(4,
            Route("\uE714", "网页有字幕", "查看浏览器扩展连接状态，播放时点悬浮球", "video", "web"),
            Route("\uE767", "无字幕 / 播客", "使用本机语音识别，点开始后才接收播放声音", "video", "audio"),
            Route("\uE8A5", "论文 / 手册", "保留原版，按段对照翻译", "pdf"),
            Route("\uE7A8", "其他软件", "框选、划词和剪贴板翻译", "screen"));
    }
}
