using System.Buffers.Binary;
using NAudio.Dsp;
using NAudio.Wave;

namespace FlowWord.Core;

// 将默认播放设备的交错音频混为单声道。重采样器跨音频包保留相位和滤波状态。
internal sealed class SpeechAudio
{
    private readonly int rate, channels, frameSize, width;
    private readonly bool floating;
    private readonly WdlResampler resampler = new();
    private float[] resampled = [];

    public SpeechAudio(WaveFormat format)
    {
        var encoding = format is WaveFormatExtensible extended ? extended.ToStandardWaveFormat().Encoding : format.Encoding;
        channels = format.Channels;
        rate = format.SampleRate;
        frameSize = format.BlockAlign;
        width = format.BitsPerSample / 8;
        floating = encoding == WaveFormatEncoding.IeeeFloat;
        if (channels is < 1 or > 32 || rate is < 8000 or > 384000 || frameSize != width * channels ||
            !(floating && format.BitsPerSample == 32 || encoding == WaveFormatEncoding.Pcm && format.BitsPerSample is 8 or 16 or 24 or 32))
            throw new NotSupportedException("当前播放设备格式不受支持，请尝试常用的 44.1 或 48 kHz 输出格式");
        resampler.SetMode(true, 2, false, 64, 32);
        resampler.SetFeedMode(true);
        resampler.SetRates(rate, SpeechBuffer.Rate);
    }

    // span 在下一次 Convert 后失效，调用方必须同步消费。
    public ReadOnlySpan<float> Convert(ReadOnlySpan<byte> bytes)
    {
        var frames = bytes.Length / frameSize;
        if (frames == 0) return [];
        var count = resampler.ResamplePrepare(frames, 1, out var input, out var start);
        for (int i = 0; i < count; i++)
        {
            float total = 0;
            for (var channel = 0; channel < channels; channel++)
            {
                var sample = bytes[(i * frameSize + channel * width)..];
                var value = width switch
                {
                    1 => (sample[0] - 128) / 128f,
                    2 => BinaryPrimitives.ReadInt16LittleEndian(sample) / 32768f,
                    3 => (sample[0] | sample[1] << 8 | (sbyte)sample[2] << 16) / 8388608f,
                    _ when floating => BinaryPrimitives.ReadSingleLittleEndian(sample),
                    _ => BinaryPrimitives.ReadInt32LittleEndian(sample) / 2147483648f,
                };
                if (float.IsFinite(value)) total += Math.Clamp(value, -1, 1);
            }
            input[start + i] = total / channels;
        }
        var capacity = (int)Math.Ceiling(count * (double)SpeechBuffer.Rate / rate) + 32;
        if (resampled.Length < capacity) resampled = new float[capacity];
        var written = resampler.ResampleOut(resampled, 0, count, capacity, 1);
        return resampled.AsSpan(0, written);
    }
}

internal sealed record SpeechSlice(int Id, bool Final, float[] Samples);

// 20 ms 一帧。保留开口前的短音频，每秒增量识别，停顿即定稿，长段限定最长 7 秒。
internal sealed class SpeechBuffer(Action<SpeechSlice> emit)
{
    public const int Rate = 16000;
    private const int Frame = Rate / 50;
    private const int Lead = Frame * 8;
    private const int Hangover = Frame * 19;
    private const int MinVoiced = Frame * 6;
    private readonly float[] audio = new float[Rate * 7];
    private readonly float[] frame = new float[Frame];
    private int buffered, used, voiced, quiet, lastPreview, id;
    private long lastPacket;

    public void Push(ReadOnlySpan<float> samples)
    {
        lastPacket = Environment.TickCount64;
        while (!samples.IsEmpty)
        {
            var count = Math.Min(Frame - buffered, samples.Length);
            samples[..count].CopyTo(frame.AsSpan(buffered));
            buffered += count;
            samples = samples[count..];
            if (buffered == Frame) { buffered = 0; ProcessFrame(); }
        }
    }

    private void ProcessFrame()
    {
        double power = 0;
        foreach (var sample in frame) power += sample * sample;
        var audible = power > Frame * .0025 * .0025;
        if (voiced == 0 && !audible)
        {
            if (used >= Lead) { Array.Copy(audio, used - Lead + Frame, audio, 0, Lead - Frame); used = Lead - Frame; }
            frame.CopyTo(audio, used);
            used += Frame;
            return;
        }
        frame.CopyTo(audio, used);
        used += Frame;
        if (audible) { voiced += Frame; quiet = 0; }
        else quiet += Frame;
        if (quiet >= Hangover || (used >= Rate * 5 && quiet >= Frame * 6))
        {
            Finish();
            return;
        }
        if (used >= audio.Length)
        {
            // 连续长句在最后一秒内找能量最低的帧切开，剩余音频原样接到下一段。
            var cut = used;
            var lowest = double.PositiveInfinity;
            // 切口后至少留 240 ms，避免紧接着暂停时余音短于最小语段而丢失。
            for (var i = used - Rate; i + Frame <= used - 2 * MinVoiced; i += Frame)
            {
                double energy = 0;
                foreach (var sample in audio.AsSpan(i, Frame)) energy += sample * sample;
                if (energy <= lowest) { lowest = energy; cut = i + Frame; }
            }
            if (voiced >= MinVoiced) emit(new SpeechSlice(id++, true, audio[..cut]));
            var carry = used - cut;
            if (carry > 0) audio.AsSpan(cut, carry).CopyTo(audio);
            lastPreview = 0;
            used = carry;
            quiet = Math.Min(carry, quiet);
            voiced = Math.Max(0, carry - quiet);
            return;
        }
        // 首条在 0.8–1.1 秒内优先选短停顿，后续保持约一秒一次。
        var firstBoundary = used >= Frame * 55 || (used >= Frame * 40 && quiet >= 2 * Frame);
        if (voiced >= MinVoiced && (lastPreview == 0 ? firstBoundary : used - lastPreview >= Rate) && quiet < Frame * 6)
        {
            emit(new SpeechSlice(id, false, audio[..used]));
            lastPreview = used;
        }
    }

    // 播放暂停后 WASAPI 可能不再回调，也要提交尚未结束的最后一句。
    public void FlushIdle()
    {
        if (Environment.TickCount64 - lastPacket >= 400 && (voiced != 0 || buffered != 0)) Finish();
    }

    public void Finish()
    {
        if (voiced >= MinVoiced)
        {
            var end = used - Math.Max(0, quiet - Frame * 5);
            if (end == used && buffered > 0)
            {
                frame.AsSpan(0, buffered).CopyTo(audio.AsSpan(used));
                end += buffered;
            }
            emit(new SpeechSlice(id++, true, audio[..end]));
        }
        used = voiced = quiet = buffered = lastPreview = 0;
    }
}
