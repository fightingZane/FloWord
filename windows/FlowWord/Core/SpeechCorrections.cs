using System.Text;
using System.Text.Json.Nodes;

namespace FlowWord.Core;

// 用户自己指定的常错词只匹配原始输入。长词优先，替换出的文字不再参与本轮匹配。
internal sealed class SpeechCorrections
{
    internal sealed record Rule(string Heard, string Wanted);
    public const string Key = "native.speechCorrections";
    public const int Limit = 64, MaxLength = 60;
    private readonly List<Rule> rules = [];
    public IReadOnlyList<Rule> Rules => rules;

    public SpeechCorrections(JsonNode? node)
    {
        if (node is not JsonArray rows) return;
        foreach (var row in rows.OfType<JsonObject>().Take(Limit))
            if (row["from"] is JsonValue a && row["to"] is JsonValue b && a.TryGetValue<string>(out var heard)
                && b.TryGetValue<string>(out var wanted)) TryAdd(heard,wanted);
    }

    public bool TryAdd(string heard, string wanted)
    {
        heard = heard.Trim(); wanted = wanted.Trim();
        if (heard.Length is 0 or > MaxLength || wanted.Length is 0 or > MaxLength || heard == wanted ||
            !heard.Any(char.IsLetterOrDigit) || heard.Any(char.IsControl) || wanted.Any(char.IsControl)) return false;
        var old = rules.FindIndex(r => r.Heard.Equals(heard, StringComparison.OrdinalIgnoreCase));
        if (old < 0 && rules.Count >= Limit) return false;
        if (old >= 0) rules.RemoveAt(old);
        rules.Insert(0, new(heard,wanted));
        return true;
    }

    public void Remove(Rule rule) => rules.Remove(rule);

    public JsonArray Serialize() => new(rules.Select(r => (JsonNode)new JsonObject
        { ["from"] = r.Heard, ["to"] = r.Wanted }).ToArray());

    private static bool InWord(char ch) => ch is < '\u2e80' && (char.IsLetterOrDigit(ch) || ch == '_');
    public string Apply(string text)
    {
        if (rules.Count == 0) return text;
        var output = new StringBuilder();
        for (var i = 0; i < text.Length;)
        {
            Rule? best = null;
            foreach (var rule in rules)
            {
                var length = rule.Heard.Length;
                if (length <= (best?.Heard.Length ?? 0) || i + length > text.Length ||
                    !text.AsSpan(i, length).Equals(rule.Heard.AsSpan(),StringComparison.OrdinalIgnoreCase)) continue;
                if (i > 0 && InWord(text[i - 1]) && InWord(text[i])) continue;
                if (i + length < text.Length && InWord(text[i + length - 1]) && InWord(text[i + length])) continue;
                best = rule;
            }
            if (best is null) output.Append(text[i++]);
            else { output.Append(best.Wanted); i += best.Heard.Length; }
            if (output.Length > 2000) return text;
        }
        return output.ToString();
    }
}
