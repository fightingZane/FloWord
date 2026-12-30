using FlowWord.Core;

namespace FlowWord.UI;

// 复用带有长文分页、语言选择和本机服务检查的问答卡。仅用户明确点“讲解”才发起首问。
internal static class PassageQuestion
{
    private static readonly List<(FloatingCard Card, SentenceView View)> windows = [];

    public static bool Open(string text, Win32.POINT at, string title, DesktopLearningSource? origin,
        string? language = null, bool explain = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var slot = windows.FirstOrDefault(item => !item.Card.Pinned && !item.Card.IsOpen);
        if (slot.Card is null)
        {
            if (windows.Count >= 4)
            {
                App.Shell?.Notice("请先关闭一张提问卡，避免覆盖未发的问题。", true);
                return false;
            }
            var view = new SentenceView { Tag = "选区提问", HasPopupTools = true, QuestionFirst = true };
            var card = new FloatingCard(view, true, null, "选区提问") { MaxHeightRatio = .78 };
            card.Dismissed += () => { view.Cancel(); view.SetText("", false); view.Source = null; };
            slot = (card, view);
            windows.Add(slot);
        }
        slot.View.Source = origin;
        slot.View.SetText(text, false, language: LearningLanguages.Known(language) ? language : null);
        var anchor = new Win32.RECT { Left = at.X, Top = at.Y, Right = at.X + 1, Bottom = at.Y + 1 };
        slot.Card.Present(title, "", anchor, false, 530);
        if (!MainWindow.NoActivateTest) slot.Card.Activate();
        slot.View.OpenQuestion(explain);
        return true;
    }
}
