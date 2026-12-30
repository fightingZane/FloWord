using FlowWord.Core;
using System.Globalization;

// 只链接生产逻辑。不引用 WinUI，不启动桌面程序，不读取实际设置、词本、剪贴板或音频。
int passed = 0;
void Check(bool valid, string name)
{
    if (!valid) throw new InvalidOperationException(name);
    Console.WriteLine($"PASS {++passed} · {name}");
}

var original = "  First paragraph.\r\n\r\n  Next\tline\u2028\u2029" + string.Join('\n', Enumerable.Repeat("Long example.", 100));
var preview = RecentLearning.Preview(original);
Check(preview.StartsWith("First paragraph. Next line Long") && preview.Length == 64 && preview.EndsWith('…')
    && original.Contains("\r\n\r\n"), "长文只显示一行摘要，原文不变");
var unicode = RecentLearning.Preview("查词 👩‍💻 e\u0301 继续看", 7);
Check(unicode == "查词 👩‍💻 e\u0301…" && StringInfo.ParseCombiningCharacters(unicode).Length == 7 &&
    RecentLearning.Preview("  你好\t 世界 ") == "你好 世界", "组合字符和表情不被切断");
var recent = new RecentLearning(false);
int start = recent.DisplayCount(19);
recent.ToggleExpansion();
int all = recent.DisplayCount(19);
int request = recent.BeginRead();
recent.ToggleVisibility();
bool hidden = recent.DisplayCount(19) == 0 && !recent.CanDisplay(request) && new RecentLearning(recent.Hidden).Hidden;
recent.ToggleVisibility();
Check(start == 3 && all == 19 && hidden && !recent.CanDisplay(request) && recent.DisplayCount(19) == 3 &&
    recent.CanDisplay(recent.BeginRead()), "默认三条，可展开和隐藏，迟到的读取不会重新暴露内容");

var drafts = new WordbookDrafts();
var clean = new WordbookDrafts.Fields("河流", "名词", "自然", "new", "en");
var edited = new WordbookDrafts.Fields("江河", "n.", "自然，水", "learning", "fr");
drafts.Track("river", 10, clean, edited);
drafts.Track("lake", 20, clean, clean with { Meaning = "湖" });
var first = drafts.Find("river")!;
drafts.Track("river", 12, clean with { Meaning = "别处更新" }, edited);
Check(drafts.Find("river")!.Version == 10 && drafts.Find("river")!.Values == edited &&
    drafts.Find("lake")!.Values.Meaning == "湖", "切词后五项草稿独立，保留开始编辑时的版本");
drafts.Track("river", 12, clean, edited with { Meaning = "新输入" });
bool staleDismiss = drafts.Discard("river", first);
drafts.Saved("river", first, 13);
var newer = drafts.Find("river")!;
drafts.Track("lake", 20, clean, clean);
Check(!staleDismiss && newer.Version == 13 && newer.Values.Meaning == "新输入" &&
    drafts.Discard("river", newer) && !drafts.Contains("river") && !drafts.Contains("lake"),
    "旧保存回调不抹掉新输入，主动放弃和还原会清理对应草稿");

var now = DateTimeOffset.UnixEpoch;
var undo = new DeletionHistory();
undo.Add("one", 1, now);
var one = undo.Current!;
undo.Add("batch", 4, now.AddSeconds(10));
var batch = undo.Current!;
undo.Expire(now.AddMinutes(1));
Check(undo.Count == 2 && undo.Current == batch && batch.Count == 4, "撤销独立保留，后一次删除优先");
undo.Add("third", 1, now.AddHours(1));
undo.Remove(batch);
var third = undo.Current;
undo.Expire(now.AddHours(24));
Check(undo.Count == 1 && undo.Current == third && third?.Token == "third" && one != third,
    "较早的撤销请求完成不影响后续删除，过期凭据清理");

Check(LookupMode.CanRefresh("apple", "apple", LookupMode.Sentence)
    && !LookupMode.CanRefresh("apple", "apple juice", LookupMode.Word)
    && !LookupMode.CanRefresh(null, "未提交的草稿", LookupMode.Smart)
    && !LookupMode.CanRefresh("apple", "apple", -1), "只允许刷新已提交且未改写的内容");
Check(LookupMode.Resolve(LookupMode.Smart, "a quiet day", true, false) == "term"
    && LookupMode.Resolve(LookupMode.Sentence, "a quiet day", true, false) == "sentence"
    && LookupMode.Resolve(LookupMode.Smart, "It is a very quiet day.", true, false) == "sentence"
    && LookupMode.Resolve(LookupMode.Word, "It is a very quiet day.", true, false) == "term"
    && LookupMode.Resolve(LookupMode.Word, "你好", false, true) == "translation"
    && LookupMode.Resolve(LookupMode.Smart, "apple", true, true) == "translation",
    "短语和整句可手动重判，中译外及指定译向保留互译");
Console.WriteLine($"PASS {passed} 个后台交互检查");
