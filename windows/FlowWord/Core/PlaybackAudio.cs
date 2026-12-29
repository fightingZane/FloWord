using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace FlowWord.Core;

// 只连接默认播放端点。回环采集不依赖麦克风，也不写出 WAV 或启动外部字幕程序。
internal static class PlaybackAudio
{
    public static async Task Read(SpeechBuffer sink, Action<string> status, CancellationToken token)
    {
        if (TestHooks.Enabled) throw new InvalidOperationException("测试实例禁止读取电脑声音");
        using var devices = new MMDeviceEnumerator();
        var attempts = 0;
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var output = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                using var capture = new WasapiLoopbackCapture(output);
                var converter = new SpeechAudio(capture.WaveFormat);
                long packets = 0;
                var ended = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
                capture.RecordingStopped += (_, e) => ended.TrySetResult(e.Exception);
                capture.DataAvailable += (_, e) =>
                {
                    if (token.IsCancellationRequested || ended.Task.IsCompleted) return;
                    try
                    {
                        var mono = converter.Convert(e.Buffer.AsSpan(0,e.BytesRecorded));
                        lock (sink) sink.Push(mono);
                        Interlocked.Increment(ref packets);
                    }
                    catch (Exception ex) { ended.TrySetResult(ex); }
                };
                token.ThrowIfCancellationRequested();
                capture.StartRecording();
                try
                {
                    status("本地识别已就绪，等待电脑播放声音");
                    var checkAt = Environment.TickCount64 + 1200;
                    var hintAt = Environment.TickCount64 + 6000;
                    while (!token.IsCancellationRequested)
                    {
                        var tick = Task.Delay(80, token);
                        if (await Task.WhenAny(tick, ended.Task) == ended.Task)
                            throw (await ended.Task) ?? new IOException("播放设备停止输出");
                        token.ThrowIfCancellationRequested();
                        lock (sink) sink.FlushIdle();
                        if (Environment.TickCount64 < checkAt) continue;
                        if (Environment.TickCount64 > hintAt && Interlocked.Read(ref packets) == 0)
                        {
                            status("尚未收到声音，请确认视频使用系统默认播放设备");
                            hintAt = long.MaxValue;
                        }
                        using var current = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                        if (current.ID != output.ID) break;
                        attempts = 0;
                        checkAt = Environment.TickCount64 + 1200;
                    }
                }
                finally { capture.StopRecording(); }
            }
            catch (Exception ex) when (ex is COMException or IOException or NAudio.MmException)
            {
                token.ThrowIfCancellationRequested();
                if (++attempts >= 5) throw new InvalidOperationException("无法连接默认播放设备，请检查耳机或扬声器后重试", ex);
                await Task.Delay(500, token);
            }
            lock (sink) sink.Finish();
            status("正在重新连接播放设备…");
        }
    }
}
