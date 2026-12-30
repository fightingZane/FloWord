using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FlowWord.Core;

namespace FlowWord.UI;

// AskPresets 「AI 讲解」的常用问题与选项，保存在本机设置 native.explain：
// { presets: [{ id, label, prompt, on }], length: brief | standard | detailed, direct, unknownHint }
// 问法模板里的 {词} 换成要讲解的词，{原句} 换成所在句；讲解卡、设置页、功能页共用
internal static class AskPresets
{
    public const string Key = "native.explain";
    public const int MaxPresets = 8, MaxLabel = 6, MaxPrompt = 300, MaxTerm = 80, MaxContext = 600;

    internal sealed record Preset(string Id, string Label, string Prompt, bool On);

    public static readonly IReadOnlyList<Preset> Defaults = new Preset[]
    {
        new("what", "是什么", "「{词}」是什么？先用一句话说清，再说明它在原句里指什么。", true),
        new("usage", "怎么用", "「{词}」一般怎么用？列出常见搭配或场景，给 2 个英文例句并附中文。", true),
        new("diff", "区别", "「{词}」和最容易混淆的 2–3 个概念有什么区别？用表格对比。", true),
        new("example", "举个例子", "用一个生活中的例子或类比，让外行也能听懂「{词}」。", true),
        new("origin", "来历", "「{词}」这个名字是怎么来的？如果是缩写，给出全称和每个词的意思。", true),
    };

    public static readonly (string Value, string Label)[] Lengths = [("brief", "简洁（约 200 字）"), ("standard", "标准（约 400 字）"), ("detailed", "详细（约 800 字）")];

    private static JsonObject Options => App.Settings.Get(Key) as JsonObject ?? new JsonObject();

    // All 全部选项（含停用的），没有保存过或保存内容无效时用默认 5 个
    public static List<Preset> All
    {
        get
        {
            if (Options["presets"] is not JsonArray list) return Defaults.ToList();
            var presets = new List<Preset>();
            foreach (var item in list.OfType<JsonObject>())
            {
                var label = Clip(item["label"]?.ToString() ?? "", MaxLabel); var prompt = Clip(item["prompt"]?.ToString() ?? "", MaxPrompt);
                if (label.Length == 0 || prompt.Length == 0) continue;
                presets.Add(new Preset(item["id"]?.ToString() is { Length: > 0 } id ? id : NewId(), label, prompt, item["on"]?.GetValue<bool>() != false));
                if (presets.Count >= MaxPresets) break;
            }
            return presets;
        }
    }

    public static List<Preset> Enabled => All.Where(preset => preset.On).ToList();
    public static string Length => Options["length"]?.ToString() is "standard" or "detailed" ? Options["length"]!.ToString() : "brief";
    // 只影响明确点击“讲解”，不影响问 AI、划选、悬停或框选提问。
    public static bool Direct => Options["direct"]?.GetValue<bool>() != false;
    public static bool AutoWord => Options["autoWordContext"]?.GetValue<bool>() != false;
    public static bool UnknownHint => Options["unknownHint"]?.GetValue<bool>() != false;

    public static Task Set(string field, JsonNode? value)
    {
        var options = (JsonObject)Options.DeepClone(); options[field] = value?.DeepClone();
        return App.Settings.Set(Key, options);
    }

    public static Task SavePresets(IEnumerable<Preset> presets) =>
        Set("presets", new JsonArray(presets.Take(MaxPresets).Select(preset => (JsonNode)new JsonObject { ["id"] = preset.Id, ["label"] = Clip(preset.Label, MaxLabel), ["prompt"] = Clip(preset.Prompt, MaxPrompt), ["on"] = preset.On }).ToArray()));

    public static Task Reset() => Set("presets", null);

    public static string NewId() => "c" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString("x") + Random.Shared.Next(16, 255).ToString("x");

    // Fill 把问法模板里的占位换成实际内容，非英语时替换默认模板里的「英文例句」，结果不超过 300 字
    public static string Fill(string prompt, string term, string context, string language = "en")
    {
        var template = LearningLanguages.Known(language) && language != "en"
            ? prompt.Replace("英文例句", LearningLanguages.Find(language).Name + "例句")
            : prompt;
        var filled = template.Replace("{词}", term).Replace("{term}", term)
            .Replace("{原句}", context.Length > 0 ? context : "（没有原句）").Replace("{context}", context.Length > 0 ? context : "（没有原句）");
        return Clip(filled, MaxPrompt);
    }

    // SaveQuestion 把自己输入的问题存成选项：问题里的词换回 {词}，名称取前 6 个字；返回名称，满了返回 null
    public static async Task<string?> SaveQuestion(string question, string term)
    {
        var presets = All;
        if (presets.Count >= MaxPresets) return null;
        var prompt = term.Length > 0 ? Regex.Replace(question, Regex.Escape(term), "{词}", RegexOptions.IgnoreCase) : question;
        var label = Clip(Regex.Replace(question.Replace(term, ""), "[\\s「」\"“”？?。.，,！!]+", ""), MaxLabel);
        if (label.Length == 0) label = "我的问题";
        presets.Add(new Preset(NewId(), label, Clip(prompt, MaxPrompt), true));
        await SavePresets(presets);
        return label;
    }

    // ResolveTermLanguage 确定讲解词条所属的学习语言：显式语言优先，其次按文字与所在句识别；不在范围内返回 null
    public static string? ResolveTermLanguage(string text, string? language = null, string? context = null)
    {
        text = text.Trim();
        if (text.Length == 0) return null;
        var enabled = LearningLanguages.Enabled;
        if (LearningLanguages.Known(language) && enabled.Contains(language!)) return language;
        if (LearningLanguageDetector.EnglishOnly(enabled)) return "en";
        var primary = LearningLanguages.Primary;
        var mode = LearningLanguages.Detect;
        if (LearningLanguageDetector.Detect(text, enabled, primary, mode) is { } direct) return direct;
        if (!string.IsNullOrWhiteSpace(context) && LearningLanguageDetector.Detect(context, enabled, primary, mode) is { } fromContext) return fromContext;
        if (enabled.Contains("ja") && (mode == "auto" || primary == "ja") && Regex.IsMatch(text, @"^[\u3400-\u9FFF]{1,12}$") && (primary == "ja" || !string.IsNullOrWhiteSpace(context)))
            return "ja";
        return null;
    }

    // IsTerm 划词工具条 / 查词页是否显示「讲解」：按当前学习语言判断短词组或术语；
    // 日韩允许不含拉丁字母、不超过 12 字；拉丁/西里尔语不超过 6 个词、80 字符，排除带句末标点的整句
    public static bool IsTerm(string text, string? language = null, string? context = null)
    {
        text = text.Trim();
        if (text.Length is 0 or > MaxTerm) return false;
        var lang = ResolveTermLanguage(text, language, context);
        if (lang is null) return false;
        if (lang is "ja" or "ko")
        {
            if (text.Length > 12 || Regex.IsMatch(text, "[、,，;；。！？!?]")) return false;
            return lang == "ja"
                ? Regex.IsMatch(text, @"[\u3041-\u3096\u309D-\u309F\u30A1-\u30FA\u30FD-\u30FF\u31F0-\u31FF\uFF66-\uFF9D\u3400-\u9FFF]")
                : Regex.IsMatch(text, @"[\u1100-\u11FF\u3131-\u318E\uA960-\uA97C\uAC00-\uD7FF\uFFA0-\uFFDC]");
        }
        var hasScript = lang switch
        {
            "en" => Regex.IsMatch(text, "[A-Za-z]") && !Regex.IsMatch(text, "[\\u3400-\\u9fff]"),
            "ru" => Regex.IsMatch(text, @"[\u0400-\u052F\u1C80-\u1C8F\u2DE0-\u2DFF\uA640-\uA69F]"),
            _ => Regex.IsMatch(text, @"[A-Za-z\u00C0-\u00D6\u00D8-\u00F6\u00F8-\u024F\u1E00-\u1EFF]") && !Regex.IsMatch(text, "[\\u3400-\\u9fff]"),
        };
        if (!hasScript) return false;
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 6 || Regex.IsMatch(text, "[,;，；]\\s")) return false;
        return words.Length == 1 || !Regex.IsMatch(text, @"[!?！？。]$|\p{L}{2,}\.$");
    }

    // LooksLikeTerm 词典没收录的词里，像专有名词或缩写的才在悬停时提示「问 AI」：
    // 全大写缩写（RLHF）、大小写混排（PyTorch、iPhone）、带数字或连字符（GPT-4、x86-64）、首字母大写（Kubernetes）；
    // strongOnly 为真时排除普通首字母大写词，防止在多拉丁语言模式下误报法语/德语句首词
    public static bool LooksLikeTerm(string word, bool strongOnly = false)
    {
        word = word.Trim();
        if (word.Length < 2 || word.Length > 40 || !Regex.IsMatch(word, "[A-Za-z]")) return false;
        if (Regex.IsMatch(word, "^[A-Z][A-Z0-9]+$")
            || Regex.IsMatch(word, "[a-z][A-Z]")
            || Regex.IsMatch(word, "[A-Za-z].*[0-9]|[0-9].*[A-Za-z]")
            || Regex.IsMatch(word, "^[A-Za-z]+-[A-Za-z0-9-]+$") && Regex.IsMatch(word, "[A-Z0-9]")) return true;
        return !strongOnly && Regex.IsMatch(word, "^[A-Z][a-z]{2,}");
    }

    public static string Clip(string text, int max)
    {
        text = Regex.Replace(text, "\\s+", " ").Trim();
        return text.Length <= max ? text : text[..max];
    }
}
