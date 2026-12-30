namespace FlowWord.Core;

// 此处只测试翻译任务调度，不连接 WinUI。真实的自动识别和语言交换另由 native-reading.ps1 验证。
internal readonly record struct TextDirection(string Source, string Target)
{
    public TextDirection Resolve(string _) => this;
}

internal static class CaptionChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        var en = new TextDirection("en", "zh-CN");
        var fr = new TextDirection("en", "fr");
        var seen = new List<(string Source, string Result, string Hint)>();
        using var service = new CaptionTranslator((pair, text, token, future) =>
            Task.FromResult(text + " / " + pair.Target), (s, t, hint) => seen.Add((s, t, hint)));
        service.Show("one", en, ["two", "three", "four"]);
        check(service.Started == 3 && seen.Last().Result == "one / zh-CN", "显示一句只预译后两行，不提前显示下一行");
        service.Show("two", en, ["three", "four"]);
        check(service.Started == 4 && service.Reused == 1 && seen.Last().Result == "two / zh-CN", "命中预译行，复用在途窗口");
        service.Show("four", en);
        service.Show("two", en, ["three", "four"]);
        check(service.Started == 4 && seen.Last().Result == "two / zh-CN", "回放窗口之外的句子无需再次翻译");
        service.Show("two", fr);
        check(service.Started == 5 && seen.Last().Result == "two / fr", "相同原文更改译向不复用旧译文");
        service.Show("two", fr, newCue: true);
        check(service.Started == 5 && seen.Last().Result == "two / fr", "连续同文的新时间轴可重绘而不重译");
        service.Show(new string('x', 6001), en);
        check(seen.Last().Result == "" && seen.Last().Source.Length == 6001 && service.Started == 5, "超长字幕不会遗留上一句的译文");
        service.Reset();
        service.Show("two", fr);
        check(service.Started == 6, "停止并重置后清除本轮译文缓存");
        for (var i = 0; i < 32; ++i) service.Show("entry " + i, fr);
        service.Show("two", fr);
        check(service.Started == 39, "已完成结果到 32 条后淘汰最早的一条");

        var slow = new TaskCompletionSource<string>();
        var current = "";
        var requests = 0;
        using var race = new CaptionTranslator((pair, text, token, future) =>
        {
            requests++;
            return text == "old" ? slow.Task : Task.FromResult("new result");
        }, (_, result, _) => current = result);
        race.Show("old", en);
        race.Show("new", en);
        slow.TrySetResult("too late");
        check(race.Cancelled == 1 && current == "new result", "晚到的旧请求不能覆盖当前行");
        race.Show("old", en);
        check(requests == 3, "取消结果不进入回放缓存");
        race.Show("draft", en, partial: true);
        race.Show("fixed", en);
        await Task.Delay(245);
        check(requests == 4 && race.Text == "fixed", "不稳定的语音预览不产生额外请求");
        race.Dispose();
        race.Show("closed", en);
        check(requests == 4 && race.Text == "", "释放字幕会话后不再接收或发送翻译");

        var faults = 0;
        using var unstable = new CaptionTranslator((_, text, _, _) =>
            ++faults == 1 ? Task.FromException<string>(new InvalidOperationException("fixture")) : Task.FromResult("restored"),
            (_, result, _) => current = result);
        unstable.Show("retry", en);
        unstable.Show("retry", en, newCue: true);
        check(faults == 2 && current == "restored", "相同字幕上一次失败后可重新翻译，不复用错误状态");

        var promoted = new TaskCompletionSource();
        using var final = new CaptionTranslator((_, text, _, _) => { promoted.TrySetResult(); return Task.FromResult("ready"); },
            (_, result, _) => current = result);
        final.Show("settled", en, partial: true);
        final.Show("settled", en);
        check(promoted.Task.IsCompletedSuccessfully && final.Started == 1,
            "语音与预览相同时定稿直接发起翻译，无需等满防抖时间");

        await Task.Delay(230);
        check(final.Started == 1, "早到的定稿只翻译一次");
        var attempts = 0;
        var ahead = new TaskCompletionSource<string>();
        using var foreground = new CaptionTranslator((_, text, _, prefetch) =>
        {
            attempts++;
            return prefetch ? ahead.Task : Task.FromResult(text);
        }, (_, result, _) => current = result);
        foreground.Show("first", en, ["next"]);
        foreground.Show("next", en);
        ahead.SetException(new OperationCanceledException());
        check(attempts == 3 && current == "next", "预译被跳过时只为当前可见行补一次普通请求");
    }
}
