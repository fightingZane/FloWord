using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Runtime.InteropServices;
using NAudio.Wave;

namespace FlowWord.Core;

internal static partial class TestHooks
{
    private static int activeFixtures;
    private static long started, firstSpeech, finalSpeech, speechCompute;
    private static int finalCount, speechCount, speechDuration;
    private static string speechLanguage = "", speechFailure = "", speechFormat = "";

    internal static void ResetSpeechStats()
    {
        if (!Enabled) return;
        started = Stopwatch.GetTimestamp();
        firstSpeech = finalSpeech = speechCompute = 0;
        finalCount = speechCount = speechDuration = 0;
        speechLanguage = speechFailure = speechFormat = "";
    }

    internal static void NoteSpeech(SpeechLine line)
    {
        if (!Enabled) return;
        var elapsed = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        if (speechCount++ == 0) firstSpeech = elapsed;
        speechCompute = line.InferenceMs;
        speechLanguage = line.Language;
        speechDuration = line.AudioMs;
        if (line.Final) { finalCount++; finalSpeech = elapsed; }
    }

    internal static void NoteSpeechFailure(string error) { if (Enabled) speechFailure = error; }

    internal static JsonObject SpeechStats() => new()
    {
        ["firstMs"] = firstSpeech, ["finalMs"] = finalSpeech, ["computeMs"] = speechCompute,
        ["audioMs"] = speechDuration, ["count"] = speechCount, ["finals"] = finalCount,
        ["language"] = speechLanguage, ["failure"] = speechFailure, ["format"] = speechFormat,
        ["activeFixtures"] = Volatile.Read(ref activeFixtures), ["model"] = SpeechModel.Present,
    };

    // 只在隔离实例按播放时钟喂入合成语音。没有测试文件时报错，绝不回退到系统设备。
    internal static async Task FeedSpeech(SpeechBuffer sink, Action<string> status, CancellationToken token)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("FLOWWORD_NATIVE_DATA")))
            throw new InvalidOperationException("需要独立的自动化测试目录");
        using var wav = new WaveFileReader(Path.Combine(AppPaths.DataDir, "input.wav"));
        // 48 kHz 样例走常见的 WASAPI 浮点格式，44.1 kHz 样例保留原始 PCM。
        var format = wav.WaveFormat;
        var sampleSource = format.SampleRate == 48000 ? wav.ToSampleProvider() : null;
        var samples = new float[format.Channels * (format.SampleRate / 20)];
        var packet = new byte[format.BlockAlign * (format.SampleRate / 20)];
        var converter = new SpeechAudio(sampleSource is null ? format : new WaveFormatExtensible(48000, 32, format.Channels));
        speechFormat = sampleSource is null ? "PCM16" : "Float32";
        Interlocked.Increment(ref activeFixtures);
        try
        {
            status("正在识别离线测试语音");
            var elapsed = Stopwatch.StartNew();
            int bytes;
            while ((bytes = sampleSource is null ? wav.Read(packet, 0, packet.Length)
                : sampleSource.Read(samples, 0, samples.Length) * sizeof(float)) > 0)
            {
                var delay = wav.CurrentTime - elapsed.Elapsed;
                if (delay > TimeSpan.Zero) await Task.Delay(delay, token);
                token.ThrowIfCancellationRequested();
                if (sampleSource is null) sink.Push(converter.Convert(packet.AsSpan(0, bytes)));
                else sink.Push(converter.Convert(MemoryMarshal.AsBytes(samples.AsSpan())[..bytes]));
            }
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(80, token);
                sink.FlushIdle();
            }
        }
        finally { Interlocked.Decrement(ref activeFixtures); }
    }
}
