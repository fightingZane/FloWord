using FlowWord.Core;

// 仅使用自制文本。这里不引用 WinUI、播放器、音频输入、网络服务或应用数据目录。
static void Check(string scenario, bool passed)
{
    if (!passed) throw new InvalidOperationException(scenario);
    Console.WriteLine("PASS " + scenario);
}

if (args.Contains("--reading-only"))
{
    ReadingChecks.Run(Check);
    return;
}

var shelf = new TranscriptShelf();
var history = new CaptionHistory();
history.Receive("One", "", "", false);
shelf.Active?.Append(history.Current, 0, 1);
shelf.SetRecording(false);
Check("default off", shelf.Active is null && !shelf.Unsaved && shelf.Finished.Count == 0);

shelf.SetRecording(true);
shelf.Active!.Append(history.Current, 0, 1);
shelf.SetRecording(false);
Check("ignore provisional captions", !shelf.Unsaved && shelf.Finished.Count == 0);

shelf.SetRecording(true);
var first = shelf.Active!;
history.Receive("One", "", "", true);
first.Append(history.Current, .5, 1.5);
var beforeTranslation = first.Revision;
history.Receive("One", "一", "", true);
first.Append(history.Current, .5, 1.5);
first.Append(history.Current with { Translation = "" }, .5, 1.5);
first.MarkExported(beforeTranslation);
Check("stale export cannot hide a late translation", first.Unsaved && first.Count == 1 &&
    first.Format(false).ReplaceLineEndings("\n") == "One\n一\n\n");

shelf.SetRecording(false);
shelf.SetRecording(false);
Check("stop twice keeps one exportable copy", shelf.Active is null && shelf.Finished.Single() == first &&
    first.Format(true).ReplaceLineEndings("\n") == "1\n00:00:00,500 --> 00:00:01,500\nOne\n一\n\n");

shelf.SetRecording(true);
var second = shelf.Active!;
history.Receive("Two", "二", "", true);
second.Append(history.Current, 2, 3);
first.MarkExported(first.Revision);
shelf.SetRecording(true);
Check("export prior session while recording next", shelf.Active == second && shelf.Unsaved &&
    !first.Unsaved && !second.Format(false).Contains("One") && !first.Format(false).Contains("Two"));

shelf.SetRecording(false);
_ = second.Format(true); // 仅打开另存窗口或写入失败，都不能标成已写入。
shelf.Forget(first);
Check("dismiss one session after cancelled export", shelf.Finished.Single() == second &&
    first.Count == 0 && second.Unsaved && second.Count == 1);
second.MarkExported(second.Revision);
Check("successful save clears warning but allows re-export", !shelf.Unsaved && second.Format(false).Contains("二"));

var drafts = new WordbookDrafts();
var saved = new WordbookDrafts.Fields("光", "名词", "阅读", "new", "en");
var edited = saved with { Meaning = "光线" };
drafts.Track("a", 3, saved, edited);
var submitted = drafts.Find("a")!;
drafts.Track("b", 4, saved, saved);
drafts.Track("a", 9, saved, edited);
Check("reading another card preserves draft and original version", drafts.HasChanges &&
    !drafts.Contains("b") && drafts.Find("a") == submitted && submitted.Version == 3);
drafts.Track("a", 3, saved, edited with { Tags = "复习" });
drafts.Saved("a", submitted, 10);
Check("edits during save survive old completion", !drafts.Discard("a", submitted) &&
    drafts.Find("a") is { Version: 10, Values.Tags: "复习" });
drafts.Saved("a", drafts.Find("a")!, 11);
Check("last draft saved clears exit warning", !drafts.HasChanges);
