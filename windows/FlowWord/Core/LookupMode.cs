using System.Text.RegularExpressions;

namespace FlowWord.Core;

internal static class LookupMode
{
    internal const int Smart = 0, Word = 1, Sentence = 2;

    private static bool EndsSentence(string text) => Regex.IsMatch(text, "[.!?。！？…][\"'”’」』）)】\\]]*\\s*$");

    internal static string EntryKind(string text) => text.Length > 150 || EndsSentence(text)
        ? "sentence" : text.Any(char.IsWhiteSpace) ? "phrase" : "word";

    // 迷你窗允许交换译向，正反两面都要能作为词条正文保存。
    internal static bool CanSaveMini(bool knownLanguage, string input, string result) =>
        knownLanguage && input.Length <= 2000 && result.Length <= 2000 &&
        !string.IsNullOrWhiteSpace(input) && !string.IsNullOrWhiteSpace(result);

    // 历史恢复、示例句和未提交的草稿不因下拉框选中项变化而发送请求。
    internal static bool CanRefresh(string? submitted, string input, int selected) =>
        selected is Smart or Word or Sentence && !string.IsNullOrWhiteSpace(submitted) && submitted == input;

    internal static string Resolve(int mode, string text, bool canLearn, bool manualDirection)
    {
        if (!canLearn || (manualDirection && mode != Word)) return "translation";
        if (mode == Word) return "term";
        if (mode == Sentence || text.Split(' ').Length > 4 || EndsSentence(text))
            return "sentence";
        return "term";
    }
}
