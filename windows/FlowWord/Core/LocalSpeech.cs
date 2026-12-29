using System.Diagnostics;
using System.Threading.Channels;
using Whisper.net;

namespace FlowWord.Core;

internal sealed record SpeechLine(string Text, string Language, bool Final, int Id, int AudioMs, long InferenceMs);

// 捕获与推理解耦，最多保留两个待处理窗口。切换原文语言时旧任务会取消并释放本地模型。
internal static class LocalSpeech
{
    private static readonly SemaphoreSlim decoder = new(1, 1);
    public static string ModelLanguage(string source) => source is "zh-CN" or "zh-TW" ? "zh" : source;

    public static async Task Listen(string source, Action<SpeechLine> publish, Action<string> status,
        Func<SpeechBuffer, Action<string>, CancellationToken, Task> input, CancellationToken token)
    {
        await decoder.WaitAsync(token);
        try
        {
            var model = await SpeechModel.Load(token);
            token.ThrowIfCancellationRequested();
            using var factory = WhisperFactory.FromBuffer(model, new WhisperFactoryOptions { UseGpu = false });
            var language = ModelLanguage(source);
            var builder = factory.CreateBuilder()
                .WithThreads(Math.Clamp(Environment.ProcessorCount / 2, 1, 5))
                .WithAudioContextSize(400).WithSingleSegment().WithNoContext()
                .WithMaxTokensPerSegment(96).WithTemperature(0).WithTemperatureInc(0).WithProbabilities();
            if (language == TextDirection.Auto) builder.WithLanguageDetection();
            else builder.WithLanguage(language);
            await using var processor = builder.Build();
            token.ThrowIfCancellationRequested();

            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
            var queue = Channel.CreateBounded<SpeechSlice>(new BoundedChannelOptions(2)
            {
                SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest,
            });
            var buffer = new SpeechBuffer(chunk => queue.Writer.TryWrite(chunk));
            async Task Feed()
            {
                try
                {
                    await input(buffer, status, lifetime.Token);
                    if (!lifetime.IsCancellationRequested) buffer.Finish();
                    queue.Writer.TryComplete();
                }
                catch (Exception ex) { queue.Writer.TryComplete(ex); }
            }

            var capture = Feed();
            try
            {
                var utterance = -1;
                var detected = language;
                await foreach (var chunk in queue.Reader.ReadAllAsync(token))
                {
                    token.ThrowIfCancellationRequested();
                    if (chunk.Id != utterance)
                    {
                        utterance = chunk.Id;
                        detected = language;
                    }
                    // 自动模式只在新语段首次识别时判语种，同一语段修订沿用识别结果。
                    processor.ChangeLanguage(detected);
                    var start = Stopwatch.GetTimestamp();
                    await foreach (var segment in processor.ProcessAsync(chunk.Samples, token))
                    {
                        token.ThrowIfCancellationRequested();
                        var text = SpeechDraft.Prepare(segment.Text, segment.Language, chunk.Final,
                            chunk.Samples.Length / 16, segment.Tokens.Select(t => (t.Text ?? string.Empty, t.Probability)));
                        if (segment.NoSpeechProbability >= .65 || segment.Probability < .24 ||
                            !text.Any(char.IsLetterOrDigit)) continue;
                        var code = segment.Language;
                        if (language == TextDirection.Auto && (code == "zh" || LearningLanguages.Known(code)))
                            detected = code;
                        if (code == "zh" || language == "zh")
                        {
                            code = source == "zh-TW" ? "zh-TW" : "zh-CN";
                            text = TextDirection.Chinese(text, code);
                            // Windows 对「後」存在一对多映射，简体听写使用「后」。
                            if (code == "zh-CN") text = text.Replace('後', '后');
                        }
                        else if (!LearningLanguages.Known(code)) code = source;
                        publish(new SpeechLine(text, code, chunk.Final, chunk.Id, chunk.Samples.Length / 16,
                            (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds));
                    }
                }
            }
            finally
            {
                lifetime.Cancel();
                await capture;
            }
        }
        finally { decoder.Release(); }
    }
}
