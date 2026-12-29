using System.Text.RegularExpressions;

namespace FlowWord.Core;

// 一个可见字幕和后两条时间轴共用在途任务。语音没有可靠时间轴，先显示临时原文，再翻译稳定的片段。
internal sealed class CaptionTranslator(Func<TextDirection, string, CancellationToken, bool, Task<string>> translate,
    Action<string, string, string> display) : IDisposable
{
    private sealed class Work(string text, TextDirection direction)
    {
        public readonly string Text = text;
        public readonly TextDirection Direction = direction;
        public readonly CancellationTokenSource Stop = new();
        public string? Result;
    }

    private readonly Dictionary<string, Work> window = new(StringComparer.Ordinal);
    private Work? current;
    private bool stopped;
    public int Started { get; private set; }
    public int Reused { get; private set; }
    public int Cancelled { get; private set; }
    public string Text => current?.Text ?? "";

    public static string LastSpeech(string raw)
    {
        // Windows 可能一次返回多行历史文字，只保留当前一句，避免不断发送旧段落。
        var clean = Regex.Replace(raw, @"\s+", " ").Trim();
        var line = Regex.Split(clean, @"(?<=[。！？])\s*|(?<=[.!?])\s+").LastOrDefault(s => !string.IsNullOrWhiteSpace(s))?.Trim() ?? "";
        return line.Length <= 1200 ? line : line[^1200..].TrimStart();
    }

    public void Show(string raw, TextDirection direction, IEnumerable<string>? following = null, bool partial = false)
    {
        if (stopped) return;
        var text = raw.Trim();
        var keep = new[] { text }.Concat((following ?? []).Take(2).Select(s => s.Trim()))
            .Where(s => s.Length is > 0 and <= 6000).Distinct(StringComparer.Ordinal).ToArray();
        foreach (var (key, work) in window.ToArray())
            if (!keep.Contains(key) || work.Direction != direction.Resolve(key)) Remove(work);

        if (text.Length == 0)
        {
            if (current is not null) display("", "", "等待下一句");
            current = null;
        }
        foreach (var key in keep)
        {
            var primary = key == text;
            if (window.TryGetValue(key, out var existing))
            {
                if (primary && current != existing)
                {
                    current = existing;
                    Reused++;
                    display(key, existing.Result ?? "", existing.Result is null ? "正在翻译" : "已预译");
                }
                continue;
            }
            var work = new Work(key, direction.Resolve(key));
            window[key] = work;
            if (primary)
            {
                current = work;
                display(key, "", partial ? "听写中" : "正在翻译");
            }
            _ = Run(work, !primary, primary && partial);
        }
    }

    private async Task Run(Work work, bool prefetch, bool partial)
    {
        var token = work.Stop.Token;
        try
        {
            if (partial) await Task.Delay(190, token);
            token.ThrowIfCancellationRequested();
            Started++;
            var result = await translate(work.Direction, work.Text, token, prefetch);
            if (token.IsCancellationRequested || stopped) return;
            work.Result = result;
            if (current == work) display(work.Text, result, "");
        }
        catch (Exception error)
        {
            if (token.IsCancellationRequested || stopped) return;
            if (current == work && prefetch)
            {
                // 跳转到正在预译的行时，低优先级请求如果被跳过，改用前台请求补齐。
                await Run(work, false, false);
                return;
            }
            if (current == work) display(work.Text, "", error is OperationCanceledException ? "已取消" : error.Message);
            else Remove(work);
        }
    }

    private void Remove(Work work)
    {
        if (!window.Remove(work.Text)) return;
        if (work.Result is null) Cancelled++;
        work.Stop.Cancel();
        work.Stop.Dispose();
    }

    public void Reset()
    {
        current = null;
        foreach (var work in window.Values.ToArray()) Remove(work);
    }

    public void Dispose() { stopped = true; Reset(); }
}
