namespace FlowWord.Core;

// 仅在当前主窗口保留删除凭据。与普通通知和普通通知的计时器完全独立。
internal sealed class DeletionHistory
{
    internal sealed record Deletion(string Token, int Count, DateTimeOffset Expires);
    private readonly List<Deletion> actions = [];
    internal Deletion? Current => actions.Count == 0 ? null : actions[^1];
    internal int Count => actions.Count;

    internal void Add(string token, int count, DateTimeOffset now)
    {
        Expire(now);
        if (count > 0 && !string.IsNullOrWhiteSpace(token) && !actions.Any(item => item.Token == token))
            actions.Add(new(token, count, now.AddHours(24)));
    }

    internal void Expire(DateTimeOffset now) => actions.RemoveAll(item => item.Expires <= now);
    internal void Remove(Deletion item) => actions.Remove(item);
}
