namespace FlowWord.Core;

// 仅存于当前悬浮窗的内存。每个语段只记定稿，翻译晚到时更新同一句。
internal sealed class CaptionHistory
{
    internal sealed record Line(long Id, string Original, string Translation, string Hint)
    {
        public string CopyText => Translation.Length > 0 ? Original + Environment.NewLine + Translation : Original;
    }
    private readonly List<Line> entries = [];
    private Line live = new(0, "", "", "");
    private Line? held;
    private long sequence;

    public bool Held => held is not null;
    public Line Visible => held ?? live;
    public int Count => entries.Count;
    public bool CanGoBack => entries.Count > 0 && entries[0].Id < Visible.Id;
    public bool CanGoForward => Held && entries.Count > 0 && entries[^1].Id > Visible.Id;

    public void Receive(string text, string translation, string hint, bool completed)
    {
        var same = live.Original == text && text.Length != 0;
        live = new Line(same ? live.Id : ++sequence, text, translation, hint);
        if (held?.Id == live.Id && translation.Length > 0) held = live;
        if (completed) Commit();
    }

    public void Commit()
    {
        if (live.Original.Length == 0) return;
        if (entries.Count > 0 && entries[^1].Id == live.Id) entries[^1] = live;
        else
        {
            entries.Add(live);
            if (entries.Count > 32) entries.RemoveAt(0);
        }
    }

    public void Toggle()
    {
        if (Held) held = null;
        else if (live.Original.Length > 0) held = live;
    }

    public void Step(int delta)
    {
        var id = Visible.Id;
        var item = delta < 0 ? entries.FindLast(x => x.Id < id) : entries.Find(x => x.Id > id);
        if (item is not null) held = item;
    }

    public void Clear()
    {
        entries.Clear();
        held = null;
        live = new Line(0, "", "", "");
        sequence = 0;
    }
}
