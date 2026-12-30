namespace FlowWord.Core;

// 仅存于当前悬浮窗的内存。每个语段只记定稿，翻译晚到时更新同一句。
internal sealed class CaptionHistory
{
    internal readonly record struct Origin(string Source, string Target, bool Speech, double? Seconds = null);
    internal sealed record Line(long Id, string Original, string Translation, string Hint, Origin Origin = default, bool Final = false)
    {
        public string CopyText => Translation.Length > 0 ? Original + Environment.NewLine + Translation : Original;
    }
    private readonly List<Line> entries = [];
    private Line live = new(0, "", "", "");
    private Line? held;
    private long sequence;

    public bool Held => held is not null;
    public Line Visible => held ?? live;
    public Line Current => live;
    public int Count => entries.Count;
    public bool CanGoBack => entries.Count > 0 && entries[0].Id < Visible.Id;
    public bool CanGoForward => Held && entries.Count > 0 && entries[^1].Id > Visible.Id;

    public bool Contains(long id) => live.Id == id || held?.Id == id || entries.Exists(item => item.Id == id);

    public void Receive(string text, string translation, string hint, bool completed, Origin origin = default)
    {
        var same = live.Original == text && text.Length != 0 && live.Origin == origin;
        if (!same && live.Translation.Length == 0 && live.Hint is "正在翻译" or "听写中")
        {
            // 新句会撤掉上一句的请求。旧行回看时不要永远显示加载状态。
            var previous = live with { Hint = "仅原文" };
            if (held?.Id == live.Id) held = previous;
            if (entries.Count > 0 && entries[^1].Id == live.Id) entries[^1] = previous;
        }
        live = new Line(same ? live.Id : ++sequence, text, translation, hint, origin, completed);
        if (held?.Id == live.Id) held = live;
        if (completed) Commit();
    }

    public void Commit()
    {
        if (live.Original.Length == 0) return;
        if (!live.Final) live = live with { Final = true };
        if (held?.Id == live.Id) held = live;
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
