using System.Globalization;
using System.Text;

namespace FlowWord.Core;

internal static class ExampleMatch
{
    // 词位是原句中的 UTF-16 下标。已有词位失效时不替换成另一个同形词。
    internal static int Find(string sentence, string term, int? at, string language)
    {
        if (string.IsNullOrWhiteSpace(term) || term.Length >= sentence.Length) return -1;
        bool Complete(int start) => language is "ja" or "ko" ||
            (Boundary(sentence, start) && Boundary(sentence, start + term.Length));
        if (at is int saved)
            return saved >= 0 && saved <= sentence.Length - term.Length && Complete(saved) &&
                sentence.AsSpan(saved, term.Length).Equals(term, StringComparison.OrdinalIgnoreCase) ? saved : -1;

        var offset = 0;
        while (offset <= sentence.Length - term.Length)
        {
            var hit = sentence.IndexOf(term, offset, StringComparison.OrdinalIgnoreCase);
            if (hit < 0 || Complete(hit)) return hit;
            offset = hit + 1;
        }
        return -1;
    }

    // 连字符和撇号夹在两个字母之间时属于同一个词，单独作引号时仍是边界。
    private static bool Boundary(string text, int index)
    {
        if (index == 0 || index == text.Length) return true;
        static bool Join(char c) => c is '-' or '\'' or '’';
        bool Part(int i)
        {
            if (i < 0 || i >= text.Length) return false;
            if (i > 0 && char.IsLowSurrogate(text[i])) i--;
            return text[i] == '_' || Rune.TryGetRuneAt(text, i, out var rune) &&
                (Rune.IsLetterOrDigit(rune) || Rune.GetUnicodeCategory(rune) is
                    UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark);
        }
        if (Part(index - 1) && Part(index)) return false;
        if (Join(text[index - 1]) && Part(index - 2) && Part(index)) return false;
        if (Join(text[index]) && Part(index - 1) && Part(index + 1)) return false;
        return true;
    }
}
