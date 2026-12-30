using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace FlowWord.Core;

// 只连接选定的播放端点。回环采集不依赖麦克风，也不写出 WAV 或启动外部字幕程序。
internal static class PlaybackAudio
{
    internal const string Key = "native.speechOutput";
    private static volatile string? selected;
    private static int peak;
    private static long measuredAt;
    public static string Selected => selected ??= App.Settings.Text(Key) ?? "";
    public static int Level => Environment.TickCount64 - Interlocked.Read(ref measuredAt) < 350 ? Volatile.Read(ref peak) : 0;

    public static async Task Select(string value)
    {
        await App.Settings.Set(Key, System.Text.Json.Nodes.JsonValue.Create(value));
        selected = value;
    }

    public static List<(string Id, string Name)> Outputs()
    {
        var result = new List<(string, string)>();
        if (TestHooks.Enabled) return result;
        using var devices = new MMDeviceEnumerator();
        foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            using (device) result.Add((device.ID, device.FriendlyName));
        }
        return result;
    }

    private static MMDevice Connect(MMDeviceEnumerator devices, string id)
    {
        if (string.IsNullOrEmpty(id)) return devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            if (device.ID == id) return device;
            device.Dispose();
        }
        throw new IOException("所选播放设备不可用");
    }

    public static async Task Read(SpeechBuffer sink, Action<string> status, CancellationToken token)
    {
        if (TestHooks.Enabled) throw new InvalidOperationException("测试实例禁止读取电脑声音");
        using var devices = new MMDeviceEnumerator();
        var attempts = 0;
        while (!token.IsCancellationRequested)
        {
            try
            {
                var deviceId = Selected;
                using var output = Connect(devices, deviceId);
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
                        float loudest = 0;
                        foreach (var sample in mono) loudest = Math.Max(loudest, Math.Abs(sample));
                        Volatile.Write(ref peak, (int)Math.Clamp(Math.Sqrt(loudest) * 100, 0, 100));
                        Interlocked.Exchange(ref measuredAt, Environment.TickCount64);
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
                        if (deviceId != Selected) break;
                        if (Environment.TickCount64 < checkAt) continue;
                        if (Environment.TickCount64 > hintAt && Interlocked.Read(ref packets) == 0)
                        {
                            status("尚未收到声音，请确认视频与所选输出设备一致");
                            hintAt = long.MaxValue;
                        }
                        if (deviceId.Length == 0)
                        {
                            using var current = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                            if (current.ID != output.ID) break;
                        }
                        else if (output.State != DeviceState.Active) break;
                        attempts = 0;
                        checkAt = Environment.TickCount64 + 1200;
                    }
                }
                finally { capture.StopRecording(); }
            }
            catch (Exception ex) when (ex is COMException or IOException or NAudio.MmException)
            {
                token.ThrowIfCancellationRequested();
                if (++attempts >= 5) throw new InvalidOperationException("无法连接所选播放设备，请重新选择耳机或扬声器", ex);
                await Task.Delay(500, token);
            }
            lock (sink) sink.Finish();
            status("正在重新连接播放设备…");
        }
    }
}
