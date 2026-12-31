namespace FlowWord.Core;

// 托盘和设置页共用同一份退出判断，不依赖弹窗里的文案。
internal readonly record struct ExitState(bool Captions, bool Drafts, bool Exporting)
{
    internal bool NeedsConfirmation => Captions || Drafts || Exporting;
    internal bool CanDiscard(ExitState current) => !Exporting && NeedsConfirmation && this == current;

    internal string Summary => (Captions || Exporting, Drafts) switch
    {
        (true, true) => "未导出字幕和词本草稿",
        (true, false) => "未导出字幕",
        (false, true) => "词本草稿",
        _ => ""
    };
}
