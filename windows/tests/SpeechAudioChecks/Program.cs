using System.Runtime.InteropServices;
using FlowWord.Core;
using NAudio.Wave;

// 直接测试桌面版使用的重采样与语段切分代码，不连接播放设备。
int checks = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
    Console.WriteLine($"PASS {++checks} · {name}");
}

foreach (var bits in new[] { 8, 16, 24, 32 })
{
    var format = new WaveFormat(44100, bits, 2);
    var converter = new SpeechAudio(format);
    var data = new byte[format.AverageBytesPerSecond];
    for (int i = 0; i < data.Length; i += format.BlockAlign)
    {
        // 左 -0.5、右 0，合成后音量应为 -0.25。
        if (bits == 8) { data[i] = 64; data[i + 1] = 128; }
        else data[i + bits / 8 - 1] = 0xC0;
    }
    var output = new List<float>();
    for (int index = 0; index < data.Length;)
    {
        int bytes = Math.Min(701 * format.BlockAlign, data.Length - index);
        output.AddRange(converter.Convert(data.AsSpan(index,bytes)).ToArray());
        index += bytes;
    }
    Check(Math.Abs(output.Count - 16000) <= 4 && Math.Abs(output.Skip(50).Average() + .25f) < .002,
        $"44.1 kHz PCM {bits} 位，跨包相位连续并保留负数符号");
}

foreach (int channels in new[] { 1,2,6,8 })
{
    var data = new float[48000 * channels];
    for (int i = 0; i < data.Length; i += channels) data[i] = .5f;
    data[4] = float.NaN;
    data[7] = float.PositiveInfinity;
    var converter = new SpeechAudio(new WaveFormatExtensible(48000, 32, channels));
    var output = converter.Convert(MemoryMarshal.AsBytes(data.AsSpan())).ToArray();
    Check(output.All(float.IsFinite) && Math.Abs(output.Length - 16000) <= 3 &&
        Math.Abs(output.Skip(100).Average() - .5f/channels)<.002, $"48 kHz 浮点 {channels} 声道与异常数值");
}

List<SpeechSlice> results = [];
var segments = new SpeechBuffer(results.Add);
segments.Push(new float[48000]);
segments.Push(Enumerable.Repeat(.2f,640).ToArray());
segments.Push(new float[16000]);
Check(results.Count==0, "持续静音与短促的点击声不会生成待识别窗口");
var speech = Enumerable.Repeat(.12f, 35200).ToArray();
segments.Push(speech);
segments.Push(new float[8000]);
Check(results.Count(x=>x.Final)==1 && results[0].Final==false && results[^1].Final, "先出临时字幕，停顿后只定稿一次");
Check(results[^1].Samples.Count(x=>x!=0)==speech.Length, "开口处和句末不截字");

results.Clear();
segments = new SpeechBuffer(results.Add);
segments.Push(Enumerable.Repeat(.1f,6400).ToArray());
Thread.Sleep(450);
segments.FlushIdle();
segments.FlushIdle();
Check(results is [{ Final:true }], "无新音频包时仍能定稿且不会重复");

results.Clear();
segments = new SpeechBuffer(results.Add);
var longAudio=Enumerable.Range(0,16000*21+157).Select(i=>(float)(.08+((i/320)%29)*.001)).ToArray();
for (int i=0;i<longAudio.Length;i+=1573)
    segments.Push(longAudio.AsSpan(i,Math.Min(1573,longAudio.Length-i)));
segments.Finish();
var finals=results.Where(item=>item.Final).ToArray();
Check(finals.Length>=3 && finals.All(x=>x.Samples.Length<=SpeechBuffer.Rate*7), "连续讲话时窗口大小有上限");
Check(finals.SelectMany(x=>x.Samples).SequenceEqual(longAudio), "跨窗口连续样本无遗漏或重复");
Console.WriteLine($"PASS {checks} 个音频检查");
