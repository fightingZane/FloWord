using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FlowWord.Core;

// 仅供查词页离线反查。按完整义项匹配，绝不把句中某个词当成整句的翻译。
internal static class ChineseLookup
{
    internal sealed record Choice(string Word, string Gloss, int Rank = 0);
    private static readonly Dictionary<string, string> Greetings = new()
    {
        ["你好"] = "hello", ["您好"] = "hello", ["大家好"] = "hello everyone", ["你好吗"] = "how are you",
        ["谢谢"] = "thank you", ["谢谢你"] = "thank you", ["不客气"] = "you're welcome", ["不用谢"] = "you're welcome",
        ["早上好"] = "good morning", ["早安"] = "good morning", ["下午好"] = "good afternoon", ["晚上好"] = "good evening",
        ["晚安"] = "good night", ["再见"] = "goodbye", ["明天见"] = "see you tomorrow", ["回头见"] = "see you later",
        ["对不起"] = "I'm sorry", ["没关系"] = "that's all right", ["没问题"] = "no problem", ["请稍等"] = "one moment, please",
        ["好久不见"] = "long time no see", ["很高兴认识你"] = "nice to meet you",
    };

    // 随包的 UTF-8 词典约 6 MB。第一次需要时在后台读入，只解析包含查询字串的分片。
    private static readonly Lazy<byte[][]> Shards = new(() =>
    {
        var path = Path.Combine(AppPaths.WebDir, "dictionary");
        if (!Directory.Exists(path)) return [];
        var shards = new List<byte[]>();
        foreach (var file in Directory.EnumerateFiles(path, "*.json"))
        {
            if (Path.GetFileNameWithoutExtension(file).Length is not (1 or 2)) continue;
            try { shards.Add(File.ReadAllBytes(file)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return shards.ToArray();
    });

    public static Task<Choice[]> Find(string input, CancellationToken token)
    {
        var trimmed = input.Trim().TrimEnd('。', '！', '？', '?', '!', '.').TrimEnd();
        if (trimmed.Length is < 1 or > 16 || !trimmed.All(c => c is >= '\u3400' and <= '\u9fff'))
            return Task.FromResult(Array.Empty<Choice>());
        var key = TextDirection.Chinese(trimmed, "zh-CN");
        if (Greetings.TryGetValue(key, out var phrase)) return Task.FromResult<Choice[]>([new(phrase, key)]);
        return Task.Run(() => Search(key, token), token);
    }

    private static Choice[] Search(string key, CancellationToken token)
    {
        var needle = Encoding.UTF8.GetBytes(key);
        var hits = new List<Choice>();
        foreach (var bytes in Shards.Value)
        {
            token.ThrowIfCancellationRequested();
            if (bytes.AsSpan().IndexOf(needle) < 0) continue;
            try
            {
                using var json = JsonDocument.Parse(bytes);
                if (json.RootElement.ValueKind != JsonValueKind.Object) continue;
                foreach (var entry in json.RootElement.EnumerateObject())
                {
                    if (entry.Value.ValueKind != JsonValueKind.Object ||
                        !entry.Value.TryGetProperty("translation", out var field) || field.ValueKind != JsonValueKind.String ||
                        field.GetString() is not { } meaning || !meaning.Contains(key, StringComparison.Ordinal)) continue;
                    int best = int.MaxValue;
                    string gloss = "";
                    int lineNo = -1;
                    foreach (var line in meaning.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        lineNo++;
                        var senses = Regex.Replace(line, @"^(?:(?:\[[^\]]+\]|[a-z]+\.)\s*)+", "");
                        var words = senses.Split([',', '，', '、', ';', '；'], StringSplitOptions.TrimEntries);
                        var index = Array.IndexOf(words, key);
                        if (index < 0) continue;
                        var score = index * 12 + lineNo * 4 + (line.StartsWith('[') ? 36 : 0);
                        if (score >= best) continue;
                        best = score;
                        gloss = line;
                    }
                    if (best == int.MaxValue) continue;
                    var word = entry.Name;
                    if (entry.Value.TryGetProperty("exams", out var exams) && exams.ValueKind == JsonValueKind.Array)
                        best -= Math.Min(4, exams.GetArrayLength()) * 2;
                    hits.Add(new(word, gloss, best + Math.Min(12, word.Length)));
                }
            }
            catch (JsonException) { /* 一片损坏时仍使用其他词条。 */ }
        }
        return hits.OrderBy(hit => hit.Rank).ThenBy(hit => hit.Word, StringComparer.Ordinal).Take(5).ToArray();
    }
}
