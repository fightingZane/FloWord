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
(string, float)[] draft = [("[_BEG_]",1f),(" Take",.99f),(" a",.98f),(" small",.95f),(" step",.4f),("s",.98f),(".",.89f)];
Check(SpeechDraft.Prepare("Take a small steps.","en",false,1100,draft)=="Take a small", "不确定的词尾按完整单词暂缓显示");
Check(SpeechDraft.Prepare("Take a small steps.","en",true,1100,draft)=="Take a small steps.", "定稿不受预览裁剪影响");
Check(SpeechDraft.Prepare("明天见。","zh",false,800,[])=="明天见。", "中文不按空格裁剪");
Check(SpeechDraft.Prepare("One more word","en",false,1000,draft)=="One more word", "分词与文本不一致时保留原文");
Check(SpeechDraft.Prepare("No, no, no!","en",true,950,[])=="No, no, no!", "允许正常的口语重复");
Check(SpeechDraft.Prepare(string.Concat(Enumerable.Repeat(" one",80)),"en",true,1400,[])=="", "异常复读不进入字幕和翻译请求");
var history = new CaptionHistory();
history.Receive(" A", "", "听写中", false);
history.Receive("A sentence", "", "正在翻译", true);
history.Toggle();
history.Receive("A sentence", "一句话", "", true);
history.Receive("Another", "下一句", "", true);
Check(history.Count==2 && history.Visible.Translation=="一句话" && history.CanGoForward, "停留时允许当前句补译，屏蔽新句抢占");
history.Step(1);
Check(history.Visible.CopyText=="Another"+Environment.NewLine+"下一句" && !history.CanGoForward, "回看可前进并复制双语");
history.Step(-1);
history.Receive("Third", "", "未联网", false);
history.Toggle();
Check(history.Visible.Original=="Third" && history.Visible.CopyText=="Third" && !history.Held, "回到直播只展示当前行，提示不进入复制内容");
history.Commit();
history.Commit();
Check(history.Count==3, "临时字幕定稿后只保留一次");
history.Step(-1);
for(int i=0;i<40;i++) history.Receive("line "+i, "", "", true);
Check(history.Count==32 && history.Visible.Original=="Another" && history.CanGoForward, "回看不受历史淘汰影响，历史限制为 32 条");
history.Clear();
Check(history.Count==0 && !history.Held && history.Visible.Original=="", "关闭后内存历史清空");
history.Receive("Same", "", "正在翻译", true, new("en", "zh-CN", false, 2));
history.Toggle();
history.Receive("Same", "相同", "", true, new("en", "zh-CN", false, 7));
Check(history.Count == 2 && history.Visible.Origin.Seconds == 2 && history.Visible.Hint == "仅原文" &&
    history.Visible.CopyText == "Same", "连续同文时间戳区分，已取消的译文不悬挂");
history.Step(1);
Check(history.Visible.Origin.Seconds == 7 && history.Visible.Translation == "相同", "回看选中行保留当时的原文和译文");
history.Clear();
history.Receive("Test", "", "听写中", false, new("en", "zh-CN", true));
history.Toggle();
history.Commit();
Check(history.Visible.Final && history.Count == 1, "预览定稿字面相同也要更新回看状态");
history.Clear();
var words = new SpeechCorrections(null);
Check(words.Apply("A test")=="A test" && !words.TryAdd("", "test") && !words.TryAdd("a","a"),"空词表不改原文，拒绝无效条目");
words.TryAdd("son", "Sun");
words.TryAdd("son lamp", "SunLamp");
words.TryAdd("SunLamp", "lamp");
words.TryAdd("床杆器","传感器");
Check(words.Apply("SON lamp and SON in person!")=="SunLamp and Sun in person!", "长词优先、不递归、英文只替换完整词");
Check(new SpeechCorrections(words.Serialize()).Apply("打开床杆器")=="打开传感器", "中文连写与词表读回");
words.TryAdd("SON","sun");
Check(words.Apply("son")=="sun" && words.Rules.Count==4,"相同听写词更新写法，不重复添加");
words.Remove(words.Rules[0]);
Check(words.Apply("son")=="son","删掉规则恢复原文");
var missingWord = Dictation.Compare("She stayed resilient after the storm.", "She stayed after the storm");
Check(missingWord.Missing.Count == 1 && missingWord.Missing[0].Value == "resilient" && missingWord.Extra.Count == 0, "听写漏一词不会错开后面的单词");
Check(Dictation.Compare("We’re here!", " WE'RE   here...").Correct, "听写等价的弯引号、大小写和句尾标点");
Check(!Dictation.Compare("He can't swim.", "He can swim.").Correct, "否定缩写有意义，不当作标点丢掉");
Check(Dictation.Compare("Café", "Cafe\u0301").Correct && !Dictation.Compare("Café", "Cafe").Correct, "组合重音归一，不忽略实际的重音错误");
Check(!Dictation.Compare("!!!", "...").Correct, "没有可判断内容时不能得分");
var japanese = Dictation.Compare("今日は雨です。", "今日は雪です");
Check(japanese.Missing.Select(m => m.Value).SequenceEqual(["雨"]) && japanese.Extra.SequenceEqual(["雪"]), "日语连写时只标错字");
Check(Dictation.Compare("今日は雨です。", "今日 は 雨 です").Correct, "日语输入加空格不误判");
var mixed = Dictation.Compare("用 USB 连接电脑。", "用usb连电脑");
Check(mixed.Missing.Count == 1 && mixed.Missing[0].Value == "接" && mixed.Extra.Count == 0, "中英混排自动切分，保留缩写");
Check(Dictation.Compare("私はコーヒーが好き。", "私はコーヒーか\u3099好き").Correct, "假名组合音保持同一个字符");
Check(Dictation.Compare("한국어를 공부합니다.", "한국어를 공부합니다").Correct, "韩语听写保持正确");
Check(Dictation.Hint("She stayed resilient.").StartsWith("S__ s_____ r________") && !Dictation.Hint("今日は雨です。").Contains("雨"), "听写提示不暴露整句");
var longLine = "When the rain stopped we walked quickly across the bridge together.";
Check(Dictation.Excerpt(longLine, Dictation.Compare(longLine, "When the rain stopped we across the bridge together.")) ==
    "stopped we walked quickly across the", "慢听片段在连续漏词两侧保留语境");
Check(Dictation.Excerpt("We made it.", Dictation.Compare("We made it.", "made it")) == "We made it", "首词漏写时切片不越界");
Check(Dictation.Excerpt("We made it.", Dictation.Compare("We made it.", "We made it it")) == "", "多写时不造出错误的朗读片段");
await CaptionChecks.Run(Check);
Console.WriteLine($"PASS {checks} 个音频检查");
