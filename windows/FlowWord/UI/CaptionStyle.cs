using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.UI.ViewManagement;

namespace FlowWord.UI;

internal static partial class LiveTranslation
{
    internal const string CinemaKey = "native.cinemaCaptions", SizeKey = "native.captionSize";
    internal static int Size => int.TryParse(App.Settings.Text(SizeKey), out var value) ? Math.Clamp(value, 16, 32) : 22;
    internal static bool Cinema => App.Settings.Flag(CinemaKey) && !new AccessibilitySettings().HighContrast;

    private sealed partial class Strip
    {
        private readonly StackPanel words = Ui.Stack(4);
        private readonly TextBlock sourceShadow = Ui.Text(""), translationShadow = Ui.Strong("", 22);
        private bool cinema, configuring;
        private string OpacityKey => cinema ? "native.cinemaOpacity" : "native.captionOpacity";

        private static Grid SubtitleLine(TextBlock label, TextBlock shadow)
        {
            shadow.IsHitTestVisible = false;
            shadow.TextAlignment = TextAlignment.Center;
            shadow.Foreground = Theme.Paint("#000000");
            shadow.RenderTransform = new TranslateTransform { Y = 1.5, X = .4 };
            AutomationProperties.SetAccessibilityView(shadow, AccessibilityView.Raw);
            return new Grid { Children = { shadow, label } };
        }

        private void Shadows()
        {
            sourceShadow.Text = cinema ? source.Text : "";
            translationShadow.Text = cinema ? translated.Text : "";
            sourceShadow.Visibility = cinema ? source.Visibility : Visibility.Collapsed;
            translationShadow.Visibility = cinema ? translated.Visibility : Visibility.Collapsed;
        }

        private int PreferredHeight => (timing.Visibility == Visibility.Visible ? 39 : 0)
            + (cinema ? 124 : 144) + Math.Max(0, LiveTranslation.Size - 22) * 3;

        private void StyleCaptions(bool resize)
        {
            cinema = Cinema;
            var size = LiveTranslation.Size;
            configuring = true;
            opacity.Value = App.Settings.Get(OpacityKey) is System.Text.Json.Nodes.JsonValue raw && raw.TryGetValue<int>(out var n)
                ? Math.Clamp(n, 35, 100) : cinema ? 80 : 90;
            configuring = false;
            background.Padding = cinema ? new Thickness(16, 4, 16, 6) : new Thickness(15, 8, 15, 12);
            words.Spacing = cinema ? 1 : 4;
            source.FontSize = sourceShadow.FontSize = Math.Round(size * .73);
            translated.FontSize = translationShadow.FontSize = size;
            source.LineHeight = sourceShadow.LineHeight = Math.Ceiling(source.FontSize * (cinema ? 1.27 : 1.42));
            translated.LineHeight = translationShadow.LineHeight = Math.Ceiling(size * (cinema ? 1.32 : 1.45));
            ApplyTheme();
            Shadows();
            if (!resize || !IsOpen) return;
            ApplyOpacity(false);
            if (history.Held) return;
            var at = AppWindow.Position;
            var frame = AppWindow.Size;
            var (_, area, scale) = Win32.MonitorAt(new Win32.POINT { X = at.X + frame.Width / 2, Y = at.Y + 10 });
            fullHeight = Math.Min(area.Height, (int)Math.Ceiling(PreferredHeight * scale));
            var height = line.Visibility == Visibility.Visible ? fullHeight : Math.Max(1, fullHeight - (int)(46 * scale));
            var y = Math.Clamp(at.Y + frame.Height - height, area.Top, area.Bottom - height);
            Placing = true;
            try { AppWindow.MoveAndResize(new RectInt32(at.X, y, frame.Width, height)); }
            finally { Placing = false; }
        }
    }
}
