using System.Text;

namespace FlowWord.Core;

// 增量结果可能在单词中间切断。仅在预览中暂缓显示最多两个不确定的词尾，定稿完整保留。
internal static class SpeechDraft
{
    public static string Prepare(string text, string language, bool final, int audioMs,
        IEnumerable<(string Token, float Probability)> tokens)
    {
        text = text.Trim();
        // 短音频偶尔会触发解码器复读。异常重复的窗口不显示，也不发送给翻译服务。
        if (text.Length > Math.Max(52, audioMs / 24) && Repeats(text)) return "";
        if (final || language is not ("en" or "fr" or "es" or "de" or "ru")) return text;

        var words = new List<(int Start, float Confidence)>();
        var literal = new StringBuilder();
        foreach (var (part, probability) in tokens)
        {
            if (string.IsNullOrEmpty(part) || part.StartsWith("[_", StringComparison.Ordinal)) continue;
            var start = literal.Length;
            var boundary = start == 0 || char.IsWhiteSpace(literal[start - 1]) || char.IsWhiteSpace(part[0]);
            literal.Append(part);
            if (!part.Any(char.IsLetterOrDigit)) continue;
            if (boundary || words.Count == 0) words.Add((start, probability));
            else words[^1] = (words[^1].Start, Math.Min(words[^1].Confidence, probability));
        }
        // 分词器可能拆开多字节字符；索引不一致时避免按错误位置裁剪。
        if (!literal.ToString().Trim().Equals(text, StringComparison.Ordinal)) return text;
        var end = literal.Length;
        for (int i = words.Count - 1; i >= Math.Max(2, words.Count - 2) && words[i].Confidence < .67f; i--)
            end = words[i].Start;
        var draft = literal.ToString(0, end).Trim().TrimEnd('.', '?', '!', ',', ';', ':', '…').TrimEnd();
        return draft.Length > 0 ? draft : text;
    }

    private static bool Repeats(string text)
    {
        var span = text.AsSpan().TrimEnd(".?!。！？");
        for (var size = 1; size <= Math.Min(48, span.Length / 6); size++)
        {
            var tail = span[^size..];
            var repeats = 1;
            for (; repeats < 6; repeats++)
            {
                if (!span.Slice(span.Length - size * (repeats + 1), size).SequenceEqual(tail)) break;
            }
            if (repeats == 6) return true;
        }
        return false;
    }
}
