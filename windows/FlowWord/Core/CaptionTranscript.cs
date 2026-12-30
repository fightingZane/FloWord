using System.Text;

namespace FlowWord.Core;

// 只包含播放期间已显示的定稿。仅在用户开启保留功能时创建本轮记录，绝不包含音频。
internal sealed class CaptionTranscript
{
    internal record Row(string Original, string Translation, double Start, double End);
    private readonly List<Row> rows = [];
    private long currentId;
    internal int Count => rows.Count;
    internal DateTime Started { get; private set; }
    internal int Revision { get; private set; }
    private int exported;
    internal bool Unsaved => Count > 0 && exported != Revision;
    internal void MarkExported(int revision)
    {
        if (revision == Revision && Count > 0) exported = revision;
    }
    internal void Append(CaptionHistory.Line line, double start, double end)
    {
        if (!line.Final || string.IsNullOrWhiteSpace(line.Original)) return;
        if (rows.Count > 0 && currentId == line.Id)
        {
            if (rows[^1].Translation == line.Translation || line.Translation.Length == 0) return;
            rows[^1] = rows[^1] with { Translation = line.Translation };
            Revision++;
            return;
        }
        if (Count == 0) Started = DateTime.Now;
        Revision++;
        currentId = line.Id;
        rows.Add(new(line.Original, line.Translation, Math.Max(0, start), Math.Max(Math.Max(0,start) + .1, end)));
    }

    internal void NewDirection() => currentId = 0;
    internal void Clear() { currentId = 0; rows.Clear(); Revision++; }

    private static string Stamp(double time)
    {
        var t = TimeSpan.FromMilliseconds(Math.Round(time * 1000));
        return $"{(long)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00},{t.Milliseconds:000}";
    }

    internal string Format(bool srt)
    {
        var output = new StringBuilder();
        int counter = 0;
        var lines = srt ? rows.Distinct().OrderBy(row => row.Start) : rows.AsEnumerable();
        foreach (var item in lines)
        {
            if (srt) output.AppendLine((++counter).ToString()).AppendLine($"{Stamp(item.Start)} --> {Stamp(item.End)}");
            output.AppendLine(item.Original.ReplaceLineEndings(" "));
            if (!string.IsNullOrWhiteSpace(item.Translation)) output.AppendLine(item.Translation.ReplaceLineEndings(" "));
            output.AppendLine();
        }
        return output.ToString();
    }
}
