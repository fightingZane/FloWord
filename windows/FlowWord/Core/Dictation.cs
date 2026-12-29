using System.Text;
using System.Text.RegularExpressions;

namespace FlowWord.Core;

// 听写以原句为准，忽略大小写、弯引号和分隔标点。用词序对齐，漏写一个词不影响后面的正确单词。
internal static class Dictation
{
    private static readonly Regex Token = new(@"[\p{L}\p{M}\p{N}]+(?:['’ʼ][\p{L}\p{M}\p{N}]+)*", RegexOptions.CultureInvariant);
    internal sealed record Result(IReadOnlyList<Match> Missing, IReadOnlyList<string> Extra, int Count)
    {
        public bool Correct => Count > 0 && Missing.Count == 0 && Extra.Count == 0;
    }

    private static string Key(Match token) => token.Value.Normalize(NormalizationForm.FormKC)
        .Replace('’', '\'').Replace('ʼ', '\'').ToUpperInvariant();

    public static string Hint(string text) => Token.Replace(text, item =>
    {
        var initial = System.Globalization.StringInfo.GetNextTextElement(item.Value);
        return initial.Length == item.Length ? "_" : initial + new string('_', Math.Min(9, item.Length - initial.Length));
    });

    public static Result Compare(string original, string typed)
    {
        if (original.Length > 1500 || typed.Length > 2000) throw new ArgumentException("听写内容过长");
        var expected = Token.Matches(original).Cast<Match>().ToArray();
        var actual = Token.Matches(typed).Cast<Match>().ToArray();
        var a = expected.Select(Key).ToArray();
        var b = actual.Select(Key).ToArray();
        var aligned = new int[a.Length + 1, b.Length + 1];
        for (var i = a.Length - 1; i >= 0; i--)
            for (var j = b.Length - 1; j >= 0; j--)
                aligned[i, j] = a[i] == b[j] ? aligned[i + 1, j + 1] + 1 : Math.Max(aligned[i + 1, j], aligned[i, j + 1]);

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
