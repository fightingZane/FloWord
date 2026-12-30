namespace FlowWord.Core;

internal static class StudyPolicy
{
    // 提示后写对仍算答对，只改变默认建议，不代用户提交评分。
    internal static int SuggestedGrade(bool incorrect, bool usedHint) => incorrect ? 0 : usedHint ? 1 : 2;
    internal static char ReplayLetter(IEnumerable<string> occupied)
    {
        var keys = occupied.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return "RJLBUY".FirstOrDefault(key => !keys.Contains("Control+" + key) && !keys.Contains("Control+Shift+" + key));
    }
}
