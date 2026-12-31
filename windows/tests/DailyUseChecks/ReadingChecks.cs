using FlowWord.Core;

internal static class ReadingChecks
{
    public static void Run(Action<string, bool> check)
    {
        static int Find(string sentence, string term, int? at = null) => ExampleMatch.Find(sentence, term, at, "en");

        check("skip partial matches before a complete word",
            Find("Started with ART.", "art") == 13 && Find("scan", "can") == -1 && Find("understand", "stand") == -1);
        check("honour exact occurrence and reject stale offsets",
            Find("I can can peaches.", "can", 6) == 6 && Find("scan can", "can", 1) == -1 &&
            Find("scan can", "can", int.MaxValue) == -1);
        check("keep compound words intact and allow quoted phrases",
            Find("can't do it", "can") == -1 && Find("stand-up", "stand") == -1 &&
            Find("'live coding' today", "live coding") == 1 && Find("arté", "arte") == -1);
        check("preserve unspaced Japanese and Korean context",
            ExampleMatch.Find("本を読む。", "読む", null, "ja") == 2 &&
            ExampleMatch.Find("책을 읽다", "책", 0, "ko") == 0);

        var max = new string('a', 2000);
        check("mini lookup save limits in both directions",
            LookupMode.CanSaveMini(true, max, max) && !LookupMode.CanSaveMini(true, "Word", max + "!") &&
            !LookupMode.CanSaveMini(true, max + "!", "Word") && !LookupMode.CanSaveMini(false, "简", "繁") &&
            !LookupMode.CanSaveMini(true, "test", "  "));
        check("sentence endings and short phrases",
            new[] { "Hi.", "How?", "Go!", "終了。", "行吗？", "「はい！」", "Really?”" }.All(x => LookupMode.EntryKind(x) == "sentence") &&
            LookupMode.EntryKind("live coding") == "phrase" && LookupMode.EntryKind("3.14") == "word");

        var drafts = new ExitState(false, true, false);
        var both = new ExitState(true, true, false);
        var writing = both with { Exporting = true };
        check("confirm only pending work and recheck before exit",
            !default(ExitState).NeedsConfirmation && drafts.NeedsConfirmation && both.CanDiscard(both) &&
            !drafts.CanDiscard(both) && !both.CanDiscard(drafts));
        check("block exit during export including changes after confirmation opens",
            writing.NeedsConfirmation && !writing.CanDiscard(writing) && !both.CanDiscard(writing));
    }
}
