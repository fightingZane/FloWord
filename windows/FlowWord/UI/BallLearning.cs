using FlowWord.Core;
using System.Text.Json.Nodes;

namespace FlowWord.UI;

internal sealed partial class BallWindow
{
    private bool avoiding, showBadge = true;
    private int dueCount, badgeVersion;
    private DateTime nextBadge;
    private string DueLabel => dueCount > 99 ? "99+" : dueCount.ToString();

    private void OnBookChanged(JsonObject state)
    {
        if (state["message"]?["type"]?.ToString() == "FLOWWORD_BOOK_CHANGED")
            dispatcher.TryEnqueue(() => _ = RefreshBadge());
    }

    private async Task RefreshBadge()
    {
        if (disposed) return;
        nextBadge = DateTime.UtcNow.AddMinutes(1);
        var id = ++badgeVersion;
        await Task.Delay(280);
        if (id != badgeVersion || disposed) return;
        var summary = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_REVIEW_SUMMARY" });
        if (disposed || id != badgeVersion || (int?)summary["count"] is not { } value || dueCount == value) return;
        dueCount = value;
        if (Visible) Render();
    }

    private bool ShouldAvoid()
    {
        var opts = BallOptions;
        showBadge = (bool?)opts["showDue"] != false;
        if ((bool?)opts["avoidFullscreen"] != true || dragging || TestHooks.Enabled) return false;
        var front = Win32.GetForegroundWindow();
        if (front == IntPtr.Zero || front == hwnd || front == App.ShellHandle || !Win32.GetWindowRect(front, out var box)) return false;
        var screen = Win32.MonitorAt(new Win32.POINT { X = (box.Left + box.Right) / 2, Y = (box.Top + box.Bottom) / 2 }).Bounds;
        if (box.Left > screen.Left || box.Right < screen.Right || box.Top > screen.Top || box.Bottom < screen.Bottom) return false;
        var process = Path.GetFileNameWithoutExtension(Win32.ProcessName(front)).ToLowerInvariant();
        if (process is "explorer" or "flowword" or "shellexperiencehost" or "searchhost") return false;
        return (bool?)opts["keepPlayers"] == false || process is not ("vlc" or "potplayermini64" or "potplayermini" or "mpv" or "mpc-hc64" or "mpc-hc" or "wmplayer" or "bilibili" or "microsoft.media.player");
    }

    private void UpdateAvoidance()
    {
        if (!disposed && ShouldAvoid() != avoiding) ApplySettings();
    }

    // 直接在已有 BGRA 画布上绘制角标，避免为数字再创建置顶窗口。
    private void PaintDue(byte[] pixels, int size)
    {
        var value = DueLabel;
        var unit = Math.Max(1, (int)Math.Round(scale * 1.65));
        var width = (value.Length * 4 + 3) * unit;
        var height = 9 * unit;
        var left = size - width - Math.Max(1, (int)(scale * 4));
        var top = Math.Max(1, (int)(scale * 6));
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var radius = Math.Min(height, width) / 2.0;
            var dx = x + .5 - Math.Clamp(x + .5, radius, width - radius);
            var dy = y + .5 - height / 2.0;
            if (dx * dx + dy * dy > radius * radius) continue;
            int col = x / unit - 2, row = y / unit - 2;
            bool ink = row is >= 0 and < 5 && col >= 0 && col % 4 < 3 && col / 4 < value.Length &&
                (Digits[value[col / 4] == '+' ? 10 : value[col / 4] - '0'] & (1 << (14 - (row * 3 + col % 4)))) != 0;
            int i = ((top + y) * size + left + x) * 4;
            pixels[i] = ink ? (byte)255 : (byte)74;
            pixels[i+1] = ink ? (byte)255 : (byte)52;
            pixels[i+2] = ink ? (byte)255 : (byte)205;
            pixels[i+3] = 255;
        }
    }

    private static readonly int[] Digits =
    [
        0b111_101_101_101_111, 0b010_110_010_010_111, 0b111_001_111_100_111, 0b111_001_111_001_111,
        0b101_101_111_001_001, 0b111_100_111_001_111, 0b111_100_111_101_111, 0b111_001_010_010_010,
        0b111_101_111_101_111, 0b111_101_111_001_111, 0b000_010_111_010_000
    ];
}
