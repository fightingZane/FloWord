using System.Text.RegularExpressions;
using Windows.Data.Text;

namespace FlowWord.UI;

// 按原文位置定位，不用 IndexOf(word) 猜是哪一个同形词。网络请求和收藏只使用所在句。
internal sealed record WordInSentence(string Word, string Sentence, int Offset, string Language)
{
    internal readonly record struct Span(int Start, int End);
    private static readonly Regex Tokens = new(@"\p{L}[\p{L}\p{M}\p{Nd}]*(?:[-'’][\p{L}\p{M}\p{Nd}]+)*", RegexOptions.Compiled);
    private static readonly Regex Spaces = new(@"\s+");
    private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
        { "mr", "mrs", "ms", "dr", "prof", "st", "vs", "e.g", "i.e" };

    public static List<Span> Split(string source, string? language)
    {
        if (language is "ja" or "ko" && Regex.IsMatch(source, @"[\u3040-\u30ff\u4e00-\u9fff\uac00-\ud7a3]"))
        {
            try
            {
                var result = new List<Span>();
                foreach (var part in new WordsSegmenter(language).GetTokens(source))
                {
                    var first = (int)part.SourceTextSegment.StartPosition;
                    var end = first + (int)part.SourceTextSegment.Length;
                    if (first >= 0 && end <= source.Length && end > first && Tokens.IsMatch(source[first..end]) &&
                        (result.Count == 0 || result[^1].End <= first)) result.Add(new(first, end));
                }
                if (result.Count > 0) return result;
            }
            catch (Exception) { /* 没有对应系统分词器时仍可按可见词组查义 */ }
        }
        return Tokens.Matches(source).Select(match => new Span(match.Index, match.Index + match.Length)).ToList();
    }

    private static bool BreakAt(string value, int i)
    {
        if (value[i] is '\n' or '\r' or '。' or '！' or '？' or '!' or '?') return true;
        if (value[i] != '.') return false;
        if (i + 1 < value.Length && !char.IsWhiteSpace(value[i+1]) && !"”’\"')".Contains(value[i + 1])) return false;
        var begin = i;
        while (begin > 0 && (char.IsLetter(value[begin - 1]) || value[begin - 1] == '.')) begin--;
        var prefix = value[begin..i];
        return !Abbreviations.Contains(prefix) && !Regex.IsMatch(prefix, @"^(?:[A-Za-z]\.)+[A-Za-z]$");
    }

    public static WordInSentence Find(string source, Span token, string language, string context = "")
    {
        var start = token.Start;
        var end = token.End;
        var word = source[start..end];
        if (context.Length > 0 && context.IndexOf(source, StringComparison.OrdinalIgnoreCase) is var located &&
            located >= 0 && context.LastIndexOf(source, StringComparison.OrdinalIgnoreCase) == located)
        {
            start += located; end += located; source = context;
        }
        var left = start;
        while (left > 0 && !BreakAt(source, left - 1)) left--;
        var right = end;
        while (right < source.Length && !BreakAt(source, right)) right++;
        if (right < source.Length && !char.IsWhiteSpace(source[right])) right++;
        while (right < source.Length && "”’\"')!?。！？".Contains(source[right])) right++;
        var before = Spaces.Replace(source[left..start], " ").TrimStart();
        var after = Spaces.Replace(source[end..right], " ").TrimEnd();
        var available = Math.Max(0, AskPresets.MaxContext - word.Length);
        var keepLeft = Math.Min(before.Length, Math.Max(available / 2, available - after.Length));
        var keepRight = Math.Min(after.Length, available - keepLeft);
        if (keepLeft > 0 && char.IsLowSurrogate(before[^keepLeft])) keepLeft--;
        if (keepRight > 0 && char.IsHighSurrogate(after[keepRight - 1])) keepRight--;
        before = before[^keepLeft..].TrimStart();
        after = after[..keepRight].TrimEnd();
        return new(word, before + word + after, before.Length, language);
    }

    public int? RepeatedPosition => Split(Sentence, Language).Count(piece =>
        Sentence[piece.Start..piece.End].Equals(Word, StringComparison.OrdinalIgnoreCase)) > 1 ? Offset : null;

    public string Question()
    {
        var same = Split(Sentence, Language).Where(piece =>
            Sentence[piece.Start..piece.End].Equals(Word, StringComparison.OrdinalIgnoreCase)).ToArray();
        var location = same.Length > 1 ? $"这句有 {same.Length} 处同形词，只解释从左到右第 {same.Count(s => s.Start < Offset) + 1} 处。" : "";
        return location + "解释所点词在原文中的用法。只写三行，不要 Markdown。第一行以“一句话：”开头，只给这里的简短中文词义。"
            + "第二行以“作用：”开头，写词性、在本句的语法成分和与哪个词搭配或修饰谁，必要时说明词形。"
            + "第三行以“常见义：”开头，列出常用词义。若只是短语，说明短语内的中心词和修饰关系，不虚构完整句子。专名按原文解释，不确定时说明。";
    }
}

internal sealed record WordExplanation(string Meaning, string Role, string General)
{
    // 讲解服务的第一行是受限摘要。不同语言与格式的标签均可解析，未识别的内容只展示，不直接入库。
    public static WordExplanation Parse(string answer)
    {
        var meaning = ""; var role = ""; var general = "";
        var extra = new List<string>();
        foreach (var row in answer.Replace("**", "").Replace("\u0060", "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var line = row.Trim().TrimStart('-', '•', ' ', '>', '#');
            var m = Regex.Match(line, @"^(一句[话話]|本句[义義]|句中[义義]|作用|句中作用|常[见見][义義]|常用[义義]|[词詞]典[释釋][义義])\s*[：:]\s*(.+)$");
            if (!m.Success) { if (line.Length > 0) extra.Add(line); continue; }
            var label = m.Groups[1].Value;
            var value = m.Groups[2].Value.Trim();
            if (label.EndsWith("作用")) role = value;
            else if (label.StartsWith("常") || label.Contains("典")) general = value;
            else if (value.Length <= 100) meaning = value;
            else extra.Add(value);
        }
        if (role.Length == 0 && extra.Count > 0) role = string.Join("\n", extra);
        return new(meaning, role, general);
    }

    // 本机只处理有充分线索的搭配，用法不确定时不把词典首义当作当前句义。
    public static WordExplanation Local(WordInSentence hit, string expression, string gloss, string part, string reason, string translated)
    {
        var word = hit.Word.ToLowerInvariant();
        var exact = string.Equals(expression, hit.Word, StringComparison.OrdinalIgnoreCase);
        var local = new WordExplanation(exact ? gloss : "", exact ? string.Join(" · ", new[] { part, reason }
            .Where(piece => piece.Length > 0 && piece != "未分类")) : "", "");
        if (hit.Language != "en" || exact && local.Meaning.Length > 0 && reason.Length > 0) return local;
        var left = hit.Sentence[..hit.Offset].TrimEnd();
        var right = hit.Sentence[(hit.Offset + hit.Word.Length)..].TrimStart();
        var near = hit.Sentence.ToLowerInvariant();
        var evidence = translated + " " + gloss;
        if (word == "bank" && Regex.IsMatch(left, @"\briver\s*$", RegexOptions.IgnoreCase))
            return new("河岸", "名词，和 river 构成 river bank。river 限定这里说的是河边的岸。", "");
        if (word == "bank" && hit.RepeatedPosition is null && Regex.IsMatch(near, @"\b(deposit|loan|money|cash|account|withdraw)\b"))
            return new("银行", "名词，附近的金融用语表明这里指办理存取款等业务的机构。", "");
        if (word == "harness" && Regex.IsMatch(left, @"\b(wiring|wire|cable)\s*$", RegexOptions.IgnoreCase))
            return new("线束", "名词，是这个名词短语的中心词，前面的词说明线束的种类。", "");
        if (word == "harness" && Regex.IsMatch(right, @"^(the\s+)?(power|energy|potential)\b", RegexOptions.IgnoreCase))
            return new("利用、发挥", "动词，后面接被利用的力量、能源或潜力。", "");
        if (word == "harness" && (Regex.IsMatch(left, @"\b(test|testing|eval|evaluation|benchmark|model|software|llm)\s*$", RegexOptions.IgnoreCase)
            || hit.RepeatedPosition is null && Regex.IsMatch(evidence, "测试框架|评测框架|測試框架|評測框架|測試工具|测试工具")))
            return new("测试或评测框架", "名词，作短语中心词。前面的名称或用途限定了这套框架的使用对象。", "");
        if (word == "can" && Regex.IsMatch(left, @"\b(I|you|we|they|he|she|it)\s*$", RegexOptions.IgnoreCase) &&
            Regex.IsMatch(right, "^[a-zA-Z]+")) return new("能、可以", "情态动词，后接动词原形，表示能力或可能。", "");
        if (word == "can" && Regex.IsMatch(left, @"\bcan$", RegexOptions.IgnoreCase) && Regex.IsMatch(right, @"^(fruit|peaches|beans|tomatoes)\b", RegexOptions.IgnoreCase))
            return new("把……装罐", "动词原形，跟在情态动词 can 后面，后接要装罐的食物。", "");
        if (word is "a" or "an" or "the" && right.Length > 0)
            return new(word == "the" ? "特指此处的对象" : "一个、一种", "冠词，限定后面的名词短语。", "");
        return local;
    }
}
