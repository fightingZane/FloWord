using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

namespace FlowWord.Core;

// 查词、阅读和实时字幕各自选择译向，不改学习语言、全局中文偏好或联网开关。
internal readonly record struct TextDirection(string Source, string Target)
{
    internal const string Auto = "auto";
    private static readonly string[] Foreign = LearningLanguages.All.Select(item => item.Code).ToArray();
    public static readonly (string Code, string Name)[] Languages =
        [.. LearningLanguages.Targets, .. LearningLanguages.All.Select(x => (x.Code, x.Name))];

    public static string Name(string code) => Languages.FirstOrDefault(item => item.Code == code).Name ?? "自动";
    public static string Checked(string? code) => Languages.Any(x => x.Code == code) ? code! : Auto;
    public bool ChineseSource => Source is "zh-CN" or "zh-TW";
    public bool ChineseTarget => Target is "zh-CN" or "zh-TW";
    public static TextDirection Read(string key)
    {
        var stored = App.Settings.Get(key) as JsonObject;
        return new(Checked(stored?["source"]?.ToString()), Checked(stored?["target"]?.ToString()));
    }

    public JsonObject ToJson() => new() { ["source"] = Source, ["target"] = Target };
    public TextDirection Resolve(string text)
    {
        var source = Source == Auto ? Detect(text) : Source;
        var target = Target == Auto ? (source is "zh-CN" or "zh-TW" ? LearningLanguages.Primary : LearningLanguages.Target) : Target;
        return new(source, target);
    }

    // 短词先按字形和明确的语言线索识别。拉丁字母无法区分时沿用主学语言，用户可手选覆盖。
    private static string Detect(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return LearningLanguages.Primary;
        var detected = LearningLanguageDetector.Detect(text, Foreign, LearningLanguages.Primary, Auto);
        if (detected is "ja" or "ko" or "ru") return detected;
        var han = text.Count(c => c is >= '\u3400' and <= '\u9fff');
        if (han > 0 && (han * 2 >= text.Count(char.IsLetter) || text.TrimStart()[0] is >= '\u3400' and <= '\u9fff'))
            return MapChinese(text, "zh-CN") is { } simplified && simplified != text ? "zh-TW" : "zh-CN";
        var latin = text.ToLowerInvariant();
        if (Regex.IsMatch(latin, @"[¿¡ñ]|(?:^|\s)(hola|gracias|usted|buenos|está|cómo|para|español)\b")) return "es";
        if (Regex.IsMatch(latin, @"[ßäö]|(?:^|\s)(hallo|danke|ich|der|die|das|ist|nicht|guten|und|wie)\b")) return "de";
        if (Regex.IsMatch(latin, @"[çœèêà]|(?:^|\s)(bonjour|merci|salut|vous|je|une|des|est|pour|les)\b")) return "fr";
        if (Regex.IsMatch(latin, @"\b(hello|thanks|the|this|that|and|is|are|you|can)\b")) return "en";
        return detected ?? "en";
    }

    // 简繁互转由 Windows 本地完成，原文没有异体字时允许结果不变。
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int LCMapStringEx(string localeName, uint flags, string source, int length,
        [Out] char[]? destination, int capacity, IntPtr version, IntPtr reserved, IntPtr sortHandle);

    private static string? MapChinese(string input, string target)
    {
        const uint Traditional = 0x04000000, Simplified = 0x02000000;
        var flags = target == "zh-TW" ? Traditional : Simplified;
        var size = LCMapStringEx("zh-CN", flags, input, input.Length, null, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (size <= 0) return null;
        var chars = new char[size];
        var count = LCMapStringEx("zh-CN", flags, input, input.Length, chars, size, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        return count > 0 ? new string(chars, 0, count) : null;
    }

    internal static string Chinese(string input, string target) => MapChinese(input, target) ??
        throw new InvalidOperationException("当前系统无法转换简繁体");

    public async Task<string> Translate(string text, CancellationToken token, bool prefetch = false)
    {
        token.ThrowIfCancellationRequested();
        if (text.Trim().Length == 0 || text.Length > 6000) throw new InvalidOperationException("请检查文字长度");
        var pair = Resolve(text);
        if (pair.Source == pair.Target) return text;
        if (pair.ChineseSource && pair.ChineseTarget) return Chinese(text, pair.Target);
        if (!App.Settings.Flag("flowword.onlineTranslation.v1")) throw new InvalidOperationException("请在翻译服务中开启联网翻译");
        var requestId = Guid.NewGuid().ToString("N");
        using var stop = token.Register(() => _ = App.Engine.Send(new JsonObject
        {
            ["type"] = "DESKTOP_TRANSLATE_CANCEL", ["requestId"] = requestId,
        }));
        var result = await App.Engine.Send(new JsonObject
        {
            ["type"] = "DESKTOP_TRANSLATE_TEXT", ["text"] = text, ["requestId"] = requestId,
            ["source"] = pair.Source, ["target"] = pair.Target, ["prefetch"] = prefetch,
        }, timeoutSeconds: 100);
        token.ThrowIfCancellationRequested();
        if (result["ok"]?.GetValue<bool>() == true && result["translation"]?.ToString() is { Length: > 0 } value) return value;
        if (result["skipped"]?.GetValue<bool>() == true) throw new OperationCanceledException();
        throw new InvalidOperationException(result["error"]?.ToString() ?? "暂时没有译文，请稍后重试");
    }
}
