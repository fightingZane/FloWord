using System.Diagnostics;
using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using Windows.Storage.Pickers;

namespace FlowWord.UI;

internal static partial class LiveTranslation
{
    private static readonly Stopwatch elapsed = new();
    private static readonly TranscriptShelf shelf = new();
    private static bool exporting;
    private static double speechStart, speechEnd;
    internal static bool KeepTranscript => shelf.Active is not null;
    internal static bool HasPendingExport => shelf.Unsaved || exporting;
    internal static bool Exporting => exporting;
    internal static IReadOnlyList<CaptionTranscript> Finished => shelf.Finished;
    internal static event Action? RecordsChanged;

    internal static void Keep(bool enabled)
    {
        shelf.SetRecording(enabled);
        strip?.UpdateExport();
        RecordsChanged?.Invoke();
    }

    internal static void Forget(CaptionTranscript item)
    {
        if (exporting) return;
        shelf.Forget(item);
        RecordsChanged?.Invoke();
    }

    internal static async Task Export(CaptionTranscript? selected = null, IntPtr owner = default)
    {
        if (exporting) return;
        var transcript = selected ?? shelf.Active;
        if (transcript is not { Count: > 0 })
        {
            App.Shell?.Notice("开启记录后，等第一句定稿再导出。", false);
            return;
        }
        exporting = true;
        try
        {
            var picker = new FileSavePicker { SuggestedFileName = $"FloWord-{transcript.Started:yyyyMMdd-HHmmss}" };
            picker.FileTypeChoices.Add("双语文本", [".txt"]);
            picker.FileTypeChoices.Add("时间轴字幕", [".srt"]);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, owner == IntPtr.Zero ? App.ShellHandle : owner);
            var file = await picker.PickSaveFileAsync();
            if (file is null) return;
            var version = transcript.Revision;
            var content = transcript.Format(file.FileType.Equals(".srt", StringComparison.OrdinalIgnoreCase));
            await Windows.Storage.FileIO.WriteTextAsync(file, content);
            transcript.MarkExported(version);
            if (owner != IntPtr.Zero && strip?.IsOpen == true) strip.ExportMessage("已导出");
            else App.Shell?.Notice("字幕已导出。", false);
        }
        catch (Exception)
        {
            if (owner != IntPtr.Zero && strip?.IsOpen == true) strip.ExportMessage("导出失败");
            App.Shell?.Notice("字幕仍在本次会话中，请换个目录重试。", true);
        }
        finally { exporting = false; RecordsChanged?.Invoke(); }
    }

    private sealed partial class Strip
    {
        private readonly Button exportButton;
        public void ExportMessage(string label) => StudyNotice(label);
        public void UpdateExport()
        {
            exportButton.Visibility = KeepTranscript ? Visibility.Visible : Visibility.Collapsed;
            exportButton.IsEnabled = shelf.Active?.Count > 0;
        }

        private readonly Border reading = new() { Visibility = Visibility.Collapsed };
        private SentenceView? inspection;
        private CaptionHistory.Line? inspected;
        private int compactHeight;
        private void Collect()
        {
            if (shelf.Active is not { } transcript) return;
            var wasEmpty = transcript.Count == 0;
            var item = history.Current;
            if (item.Origin.Speech) transcript.Append(item, speechStart, speechEnd);
            else if (previousIndex >= 0 && previousIndex < cues.Length)
                transcript.Append(item, cues[previousIndex].Start, cues[previousIndex].End);
            if (wasEmpty && transcript.Count > 0) UpdateExport();
        }

        private void UpdateInspection(CaptionHistory.Line item)
        {
            var show = history.Held && item.Original.Length is > 0 and <= 2000;
            if (show && inspected == item || !show && inspected is null) return;
            if (show && inspected?.Id == item.Id && LearningLanguages.Known(item.Origin.Source))
            {
                inspected = item;
                return;
            }
            inspection?.CloseWord();
            inspection?.Cancel();
            inspection = null;
            inspected = null;
            reading.Child = null;
            if (show)
            {
                var foreignOriginal = LearningLanguages.Known(item.Origin.Source);
                var passage = foreignOriginal ? item.Original : item.Translation;
                var language = foreignOriginal ? item.Origin.Source : item.Origin.Target;
                if (passage.Length is > 0 and <= 2000 && LearningLanguages.Known(language))
                {
                    inspected = item;
                    inspection = new SentenceView
                    {
                        PhraseHeading = true, LookupSentence = true, Tag = "实时字幕",
                        Source = new DesktopLearningSource("FloWord", "实时字幕", item.Origin.Speech ? "live-captions" : "subtitle", item.Origin.Seconds)
                    };
                    inspection.SetText(passage, false, language: language, historyTranslation: foreignOriginal ? item.Translation : item.Original);
                    reading.Child = inspection.Body;
                    if (inspection.Body.Children.FirstOrDefault() is TextBlock text)
                    {
                        text.FontSize = 18;
                        text.TextAlignment = TextAlignment.Center;
                    }
                }
            }
            var enabled = inspection is not null;
            reading.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            source.Visibility = enabled && LearningLanguages.Known(item.Origin.Source) ? Visibility.Collapsed : Visibility.Visible;
            translated.Visibility = enabled && !LearningLanguages.Known(item.Origin.Source) ? Visibility.Collapsed : Visibility.Visible;
            if (!IsOpen || enabled == (compactHeight != 0)) return;
            var at = AppWindow.Position;
            var size = AppWindow.Size;
            var (_, area, scale) = Win32.MonitorAt(new Win32.POINT { X = at.X + size.Width / 2, Y = at.Y + 20 });
            var height = Math.Min(area.Height, enabled ? Math.Max(size.Height, (int)(290 * scale)) : compactHeight);
            compactHeight = enabled ? size.Height : 0;
            Placing = true;
            try { AppWindow.MoveAndResize(new RectInt32(at.X, Math.Clamp(at.Y + size.Height - height, area.Top, area.Bottom - height), size.Width, height)); }
            finally { Placing = false; }
        }
    }
}
