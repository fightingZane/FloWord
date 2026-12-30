using System.Text.RegularExpressions;

namespace FlowWord.Core;

internal static class LookupMode
{
    internal const int Smart = 0, Word = 1, Sentence = 2;

    // 历史恢复、示例句和未提交的草稿不因下拉框选中项变化而发送请求。
    internal static bool CanRefresh(string? submitted, string input, int selected) =>
        selected is Smart or Word or Sentence && !string.IsNullOrWhiteSpace(submitted) && submitted == input;

    internal static string Resolve(int mode, string text, bool canLearn, bool manualDirection)
    {
        if (!canLearn || (manualDirection && mode != Word)) return "translation";
        if (mode == Word) return "term";
        if (mode == Sentence || text.Split(' ').Length > 4 || Regex.IsMatch(text, "[.!?。！？][\"'”’)]?$"))
            return "sentence";
        return "term";
    }
}
