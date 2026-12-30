using FlowWord.Core;
using System.Text.Json.Nodes;

// 合成文字和本次测试自建的临时文件。无 WinUI、音频、键盘、剪贴板、联网或实际用户数据。
void Check(string name, bool result)
{
    if (!result) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
}

Check("提示后答对应建议困难，错误仍重来，独立正确建议良好",
    StudyPolicy.SuggestedGrade(false, true) == 1 && StudyPolicy.SuggestedGrade(true, true) == 0 &&
    StudyPolicy.SuggestedGrade(false, false) == 2);
Check("重听键避开两种速度的全局快捷键",
    StudyPolicy.ReplayLetter(Array.Empty<string>()) == 'R' &&
    StudyPolicy.ReplayLetter(new[] { "Control+R", "Control+Shift+J" }) == 'L');

var history = new CaptionHistory();
var log = new CaptionTranscript();
history.Receive("Hello", "", "听写中", false);
log.Append(history.Current, 0, 1);
history.Receive("Hello world.", "", "正在翻译", true);
log.Append(history.Current, 1.234, 4.567);
history.Receive("Hello world.", "你好，世界。", "", true);
log.Append(history.Current, 1.234, 4.567);
for (int i = 0; i < 36; i++)
{
    history.Receive("Test " + i, "", "未翻译", true);
    log.Append(history.Current, i + 5, i + 6);
}
var srt = log.Format(true);
var clean = log.Format(false);
log.Clear();
Check("字幕只导出定稿，迟到的译文合并，时间戳准确，回看与导出各自清空",
    history.Count == 32 && srt.Contains("00:00:01,234 --> 00:00:04,567") && srt.Contains("你好，世界。") &&
    srt.Split(" --> ").Length == 38 && !clean.Contains("未翻译") && !clean.Contains("听写中") && !clean.Contains("正在翻译") && log.Count == 0);

var folder = Directory.CreateTempSubdirectory("floword-check-");
var file = Path.Combine(folder.FullName, "synthetic.json");
try
{
    var hash = BackupFile.WriteCopy(file, null, new JsonObject { ["version"] = 5 });
    BackupFile.WriteCopy(file, hash, new JsonObject { ["version"] = 6 });
    File.WriteAllText(file, "user edit");
    var blocked = false;
    try { BackupFile.WriteCopy(file, hash, new JsonObject()); }
    catch (IOException) { blocked = true; }
    Check("五份轮换不会替换手改过的文件",
        BackupFile.Slot(4, 0) == 4 && BackupFile.Slot(5, 0) == 0 && blocked &&
        File.ReadAllText(file) == "user edit" && folder.GetFiles().Length == 1);
}
finally
{
    File.Delete(file);
    folder.Delete();
}
