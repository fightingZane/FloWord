using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowWord.UI.Pages;

internal sealed class DailyGoal
{
    private const string Key = "native.dailyReviewGoal";
    private readonly TextBlock detail = Ui.Caption("");
    private readonly ProgressRing ring = new() { IsIndeterminate = false, IsActive = true, Width = 25, Height = 25 };
    private int goal = App.Settings.Get(Key) is JsonValue n && n.TryGetValue<int>(out var v) ? Math.Clamp(v, 1, 999) : 10;
    private int streak, reviews;
    private int revision;
    public readonly Button View;

    public DailyGoal()
    {
        View = new Button
        {
            Content = Ui.Row(8, ring, detail), Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
            Padding = new Thickness(3), Visibility = Visibility.Collapsed
        };
        ToolTipService.SetToolTip(View, "点击调整每日复习目标");
        var input = new NumberBox { Header = "每日复习目标（条）", Minimum = 1, Maximum = 999, SmallChange = 1,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline };
        var flyout = new Flyout();
        flyout.Opening += (_, _) => input.Value = goal;
        flyout.Content = Ui.Stack(10, input, Ui.Caption("每天完成的评分次数，撤销会扣回。"), Ui.Button("保存目标", click: async () =>
        {
            if (!double.IsFinite(input.Value)) return;
            var value = Math.Clamp((int)Math.Round(input.Value), 1, 999);
            try { await App.Settings.Set(Key, JsonValue.Create(value)); goal = value; Paint(); flyout.Hide(); }
            catch (Exception) { App.Shell?.Notice("目标未保存，请重试。", true); }
        }, accent: true));
        View.Flyout = flyout;
    }

    private void Paint()
    {
        detail.Text = $"今日 {reviews} / {goal} 条 · 连续 {streak} 天";
        Ui.AutomationName(View, detail.Text + "，调整复习目标");
        ring.Maximum = goal;
        ring.Value = Math.Min(reviews, goal);
        View.Visibility = Visibility.Visible;
    }

    public async Task Refresh()
    {
        var current = ++revision;
        var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_STUDY_ACTIVITY" });
        if (current != revision || result["days"] is not JsonArray { Count: > 0 } days) return;
        reviews = (int?)days.Last()?["reviews"] ?? 0;
        streak = (int?)result["streak"] ?? 0;
        Paint();
    }
}
