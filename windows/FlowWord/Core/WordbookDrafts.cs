namespace FlowWord.Core;

// 草稿只随主窗口存活。按词条 ID 隔离，不用选中行号或可能相同的原文作为键。
internal sealed class WordbookDrafts
{
    internal sealed record Fields(string Meaning, string Part, string Tags, string Status, string Language);
    internal sealed record Draft(long Version, Fields Values);

    private readonly Dictionary<string, Draft> drafts = new(StringComparer.Ordinal);
    internal bool HasChanges => drafts.Count != 0;

    internal Draft? Find(string id) => drafts.GetValueOrDefault(id);
    internal bool Contains(string id) => drafts.ContainsKey(id);

    internal void Track(string id, long version, Fields original, Fields values)
    {
        if (values == original) { drafts.Remove(id); return; }
        var previous = Find(id);
        if (previous?.Values == values) return;
        // 切换回来时版本可能已变。保存仍使用第一次编辑时的版本，触发词本原有的冲突保护。
        drafts[id] = new Draft(previous?.Version ?? version, values);
    }

    internal bool Discard(string id, Draft expected)
    {
        if (!ReferenceEquals(Find(id), expected)) return false;
        return drafts.Remove(id);
    }

    internal void Saved(string id, Draft submitted, long savedVersion)
    {
        if (Discard(id, submitted)) return;
        // 请求尚未返回时又输入了新内容，不能清掉这份新草稿。
        if (Find(id) is { } newer && newer.Version == submitted.Version)
            drafts[id] = newer with { Version = savedVersion };
    }
}
