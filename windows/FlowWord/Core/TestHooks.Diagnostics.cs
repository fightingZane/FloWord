using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using FlowWord.UI;

namespace FlowWord.Core;

// 仅由独立测试实例使用。只弱引用用过的窗口，以便发现关窗后还有事件或异步任务持有它们。
internal static partial class TestHooks
{
    [DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr process, uint flags);
    private sealed record CardRefs(WeakReference Card, WeakReference View, WeakReference Pixels);
    private static readonly List<CardRefs> usedCards = new();

    internal static void TrackCard(ResultCard card, SentenceView view, byte[] pixels)
    {
        usedCards.RemoveAll(item => !item.Card.IsAlive && !item.View.IsAlive && !item.Pixels.IsAlive);
        usedCards.Add(new(new(card), new(view), new(pixels)));
    }

    private static async Task<JsonObject> WindowStats(bool collect)
    {
        if (collect)
        {
            // 留出一个 UI 分发周期供 XAML 卸载完成，再在后台等待清理，避免阻塞 STA 释放 COM 对象
            await Task.Delay(150);
            await Task.Run(() => { GC.Collect(); GC.WaitForPendingFinalizers(); });
            await Task.Delay(120);
            await Task.Run(GC.Collect);
        }
        using var process = Process.GetCurrentProcess();
        return new JsonObject
        {
            ["ok"] = true, ["open"] = ResultCard.TestOpenCount,
            ["retained"] = usedCards.Count(item => item.Card.IsAlive),
            ["views"] = usedCards.Count(item => item.View.IsAlive), ["images"] = usedCards.Count(item => item.Pixels.IsAlive),
            ["privateBytes"] = process.PrivateMemorySize64, ["managed"] = GC.GetTotalMemory(false),
            ["handles"] = process.HandleCount, ["gdi"] = GetGuiResources(process.Handle, 0), ["user"] = GetGuiResources(process.Handle, 1),
        };
    }
}
