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
        public bool Partial, Waiting;
    }

    private readonly Dictionary<string, Work> window = new(StringComparer.Ordinal);
    // 回退播放复用同一会话中的成功结果。翻译方向是键的一部分，预览、错误和取消都不缓存。
    private readonly Dictionary<(TextDirection Direction, string Text), string> recent = [];
    private readonly Queue<(TextDirection Direction, string Text)> order = [];
    private Work? current;
    private bool stopped;
    public int Started { get; private set; }
    public int Reused { get; private set; }
    public int Cancelled { get; private set; }
    public string Text => current?.Text ?? "";

    public static string LastSpeech(string raw)
    {
        // 兼容含多行历史的文本输入，只保留当前一句。
        var clean = Regex.Replace(raw, @"\s+", " ").Trim();
        var line = Regex.Split(clean, @"(?<=[。！？])\s*|(?<=[.!?])\s+").LastOrDefault(s => !string.IsNullOrWhiteSpace(s))?.Trim() ?? "";
        return line.Length <= 1200 ? line : line[^1200..].TrimStart();
    }

    public void Show(string raw, TextDirection direction, IEnumerable<string>? following = null, bool partial = false, bool newCue = false)
    {
        if (stopped) return;
        var text = raw.Trim();
        var keep = new[] { text }.Concat((following ?? []).Take(2).Select(s => s.Trim()))
            .Where(s => s.Length is > 0 and <= 6000).Distinct(StringComparer.Ordinal).ToArray();
        foreach (var (key, work) in window.ToArray())
            if (!keep.Contains(key) || work.Direction != direction.Resolve(key)) Remove(work);

        if (text.Length > 6000)
        {
            current = null;
            display(text, "", "这一行太长，仅显示原文");
        }
        else if (text.Length == 0)
        {
            if (current is not null) display("", "", "等待下一句");
            current = null;
        }
        foreach (var key in keep)
        {
            var primary = key == text;
            if (window.TryGetValue(key, out var existing))
            {
                if (primary && existing.Partial && !partial)
                {
                    existing.Partial = false;
                    // 定稿已经确认了这句，结束预览等待。已经发出的请求仍然共用。
                    if (existing.Waiting)
                    {
                        existing.Waiting = false;
                        _ = Run(existing, false, false);
                    }
                    else Remember(existing);
                }
                if (primary && (current != existing || newCue))
                {
                    current = existing;
                    Reused++;
                    display(key, existing.Result ?? "", existing.Result is null ? "正在翻译" : "已预译");
                }
                continue;
            }
            var work = new Work(key, direction.Resolve(key)) { Partial = primary && partial };
            window[key] = work;
            if (recent.TryGetValue((work.Direction, key), out var replay))
            {
                work.Result = replay;
                if (primary)
                {
                    current = work;
                    Reused++;
                    display(key, replay, "");
                }
                continue;
            }
            if (primary)
            {
                current = work;
                display(key, "", partial ? "听写中" : "正在翻译");
            }
            _ = Run(work, !primary, primary && partial);
        }
    }

    private void Remember(Work work)
    {
        if (work.Partial || string.IsNullOrWhiteSpace(work.Result)) return;
        var key = (work.Direction, work.Text);
        if (!recent.TryAdd(key, work.Result)) return;
        order.Enqueue(key);
        if (order.Count > 32) recent.Remove(order.Dequeue());
    }

    private async Task Run(Work work, bool prefetch, bool partial)
    {
        var token = work.Stop.Token;
        try
        {
            if (partial)
            {
                work.Waiting = true;
                await Task.Delay(190, token);
                if (!work.Waiting) return;
                work.Waiting = false;
            }
            token.ThrowIfCancellationRequested();
            Started++;
            var result = await translate(work.Direction, work.Text, token, prefetch);
            if (token.IsCancellationRequested || stopped) return;
            work.Result = result;
            Remember(work);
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
            // 出错的工作不能继续伪装成正在翻译。同文下一次出现时允许正常重试。
            window.Remove(work.Text);
            work.Stop.Dispose();
            if (current == work)
            {
                current = null;
                display(work.Text, "", error is OperationCanceledException ? "已取消" : error.Message);
            }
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
        recent.Clear();
        order.Clear();
        foreach (var work in window.Values.ToArray()) Remove(work);
    }

    public void Dispose() { stopped = true; Reset(); }
}
