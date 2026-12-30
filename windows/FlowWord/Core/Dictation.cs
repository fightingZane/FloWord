using System.Text;
using System.Text.RegularExpressions;

namespace FlowWord.Core;

// 听写以原句为准，忽略大小写、弯引号和分隔标点。用词序对齐，漏写一个词不影响后面的正确单词。
internal static class Dictation
{
    private static readonly Regex HintWord = new(@"[\p{L}\p{M}\p{N}]+(?:['’ʼ][\p{L}\p{M}\p{N}]+)*", RegexOptions.CultureInvariant);
    // 汉字和假名通常没有词间空格。以单字和附加符号为一组，同时保留两侧完整的拉丁词和数字。
    private const string Cjk = @"\u3400-\u9fff\uf900-\ufaff\u3041-\u3096\u309d-\u309f\u30a1-\u30fa\u30fc-\u30ff\uff66-\uff9d";
    private const string Word = @"[\p{L}\p{M}\p{N}-[" + Cjk + @"]]+";
    private static readonly Regex Token = new("[" + Cjk + @"][\p{M}\uff9e\uff9f]*|[\ud840-\ud87f][\udc00-\udfff]|" +
        Word + "(?:['’ʼ]" + Word + ")*", RegexOptions.CultureInvariant);
    internal sealed record Result(IReadOnlyList<Match> Missing, IReadOnlyList<string> Extra, int Count)
    {
        public bool Correct => Count > 0 && Missing.Count == 0 && Extra.Count == 0;
    }

    private static string Key(Match token) => token.Value.Normalize(NormalizationForm.FormKC)
        .Replace('’', '\'').Replace('ʼ', '\'').ToUpperInvariant();

    public static string Hint(string text) => HintWord.Replace(text, item =>
    {
        var initial = System.Globalization.StringInfo.GetNextTextElement(item.Value);
        return initial.Length == item.Length ? "_" : initial + new string('_', Math.Min(9, item.Length - initial.Length));
    });

    // 从原句截取第一处错漏和相邻词，只朗读原文。长句不必每次从头再听。
    public static string Excerpt(string original, Result result)
    {
        if (result.Missing.Count == 0) return "";
        var tokens = Token.Matches(original);
        var first = result.Missing[0].Index;
        var at = 0;
        while (at < tokens.Count && tokens[at].Index < first) at++;
        if (at == tokens.Count || tokens[at].Index != first) return "";
        int left = Math.Max(0, at - 2), right = Math.Min(tokens.Count - 1, at + 2);
        // 连续漏掉一小段时把它读完整，不在错处正中间截断。
        for (var i = 1; i < Math.Min(result.Missing.Count, 8) && at + i < tokens.Count; i++)
        {
            if (result.Missing[i].Index != tokens[at + i].Index) break;
            right = Math.Min(tokens.Count - 1, at + i + 2);
        }
        return original[tokens[left].Index..(tokens[right].Index + tokens[right].Length)];
    }

    public static Result Compare(string original, string typed)
    {
        if (original.Length > 1500 || typed.Length > 2000) throw new ArgumentException("听写内容过长");
        var expected = Token.Matches(original).Cast<Match>().ToArray();
        var actual = Token.Matches(typed).Cast<Match>().ToArray();
        var a = expected.Select(Key).ToArray();
        var b = actual.Select(Key).ToArray();
        var aligned = new ushort[a.Length + 1, b.Length + 1];
        for (var i = a.Length - 1; i >= 0; i--)
            for (var j = b.Length - 1; j >= 0; j--)
                aligned[i, j] = a[i] == b[j] ? (ushort)(aligned[i + 1, j + 1] + 1) : Math.Max(aligned[i + 1, j], aligned[i, j + 1]);

        var missing = new List<Match>();
        var extra = new List<string>();
        int left = 0, right = 0;
        while (left < a.Length || right < b.Length)
        {
            if (left < a.Length && right < b.Length && a[left] == b[right]) { left++; right++; }
            else if (right == b.Length || (left < a.Length && aligned[left + 1, right] >= aligned[left, right + 1]))
                missing.Add(expected[left++]);
            else extra.Add(actual[right++].Value);
        }
        return new Result(missing, extra, a.Length);
    }
}
