namespace FlowWord.Core;

// 仅在本次运行中持有用户主动记录的文字。停止或另开一场不会覆盖旧记录。
internal sealed class TranscriptShelf
{
    private readonly List<CaptionTranscript> finished = [];
    internal IReadOnlyList<CaptionTranscript> Finished => finished;
    internal CaptionTranscript? Active { get; private set; }
    internal bool Unsaved => Active?.Unsaved == true || finished.Any(item => item.Unsaved);

    internal void SetRecording(bool enabled)
    {
        if (enabled) { Active ??= new CaptionTranscript(); return; }
        if (Active is { Count: > 0 } item) finished.Insert(0, item);
        Active = null;
    }

    internal void Forget(CaptionTranscript item)
    {
        if (finished.Remove(item)) item.Clear();
    }
}
