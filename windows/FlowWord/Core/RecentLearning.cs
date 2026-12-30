using System.Globalization;
using System.Text.RegularExpressions;

namespace FlowWord.Core;

// 仅生成用于列表和辅助功能的摘要。回跳、词本和翻译仍使用完整原文。
internal sealed class RecentLearning(bool hidden)
{
    public const int PreviewCount = 3;
    public const string HiddenKey = "native.home.hideRecent";

    private int version;
    public bool Hidden { get; private set; } = hidden;
    public bool Expanded { get; private set; }
    public int DisplayCount(int available) => Hidden ? 0 : Expanded ? available : Math.Min(PreviewCount, available);

    public int BeginRead() => ++version;
    public bool CanDisplay(int request) => !Hidden && request == version;

    public void Collapse()
    {
        Expanded = false;
        version++;
    }

    public void ToggleVisibility()
    {
        Hidden = !Hidden;
        Collapse();
    }

    public void ToggleExpansion() => Expanded = !Expanded;

    public static string Preview(string text, int limit = 64)
    {
        var line = Regex.Replace(text, @"\s+", " ").Trim();
        if (line.Length <= limit) return line;
        var starts = StringInfo.ParseCombiningCharacters(line);
        return starts.Length <= limit ? line : line[..starts[limit - 1]].TrimEnd() + "…";
    }

    public static string Source(string? kind, string? method) => method switch
    {
        "capture" => "框选",
        "selection" => "划词",
        "subtitle" or "live-captions" => "字幕",
        _ => kind switch { "video" => "视频", "desktop" => "桌面", "pdf" => "PDF", _ => "网页" },
    };
}
