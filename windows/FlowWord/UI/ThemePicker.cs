using FlowWord.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace FlowWord;

internal static partial class Theme
{
    internal sealed record Look(string Id, string Name, bool Dark, string Top, string Far, string Low, string Edge, string Accent, string Base);
    private static readonly AccessibilitySettings accessibility = new();
    private static readonly Look[] Looks =
    [
        new("aurora", "极光港湾", true, "#0D543F", "#162D64", "#421C42", "#402A12", "#8DE1BE", "#16242B"),
        new("iris",   "鸢尾星夜", true, "#382662", "#163A62", "#221D3E", "#622947", "#C1B0FF", "#211F39"),
        new("dusk",   "落日沙丘", true, "#712F37", "#2C2547", "#281F32", "#563416", "#FFC18B", "#2A2027"),
        new("cobalt", "深海钴蓝", true, "#0A4461", "#193478", "#091F40", "#1F264A", "#83D8FF", "#101F38"),
        new("pine", "松林夜雨", true, "#114E41", "#173636", "#152921", "#253A25", "#A0E4B0", "#132A25"),
        new("obsidian", "曜石黑金", true, "#383122", "#1F2228", "#0E1015", "#352415", "#FFD17A", "#211F1D"),
        new("berry", "黑莓酒红", true, "#62243D", "#3B1C3A", "#22152C", "#581F2C", "#FFB2C8", "#301B29"),
        new("neon", "霓虹街角", true, "#522072", "#124469", "#231955", "#551D50", "#7DEAFF", "#221A39"),
        new("slate", "月影银灰", true, "#35414B", "#27343E", "#171C25", "#242A30", "#D1E3F1", "#202830"),
        new("firefly", "萤火青柠", true, "#354523", "#143C3F", "#152A25", "#363519", "#DBF490", "#20291D"),
        new("mint",   "薄荷晴空", false, "#CAEFE5", "#D6EBFF", "#F0F9ED", "#D3E9F0", "#006858", "#EFFAF8"),
        new("peach",  "蜜桃手账", false, "#FCE0CD", "#F6DFEC", "#FFF1D9", "#EADFFA", "#963D65", "#FFF7F2"),
        new("cream", "奶油书页", false, "#FFF1CD", "#F0E4CB", "#F9E5C8", "#EFDBC2", "#804714", "#FCF6E9"),
        new("bluebell", "晴空水蓝", false, "#D4EDFF", "#BFD6F9", "#EEF7FF", "#D7DFF4", "#194F9A", "#F1F6FF"),
        new("lilac", "丁香花雾", false, "#E6DCFF", "#D7D2FF", "#F6E9FB", "#D4E5FA", "#5D4197", "#F6F2FF"),
        new("sakura", "早春樱花", false, "#FFDDE7", "#F4D0DC", "#F6E9E5", "#FFD8DC", "#9F3157", "#FFF5F6"),
        new("matcha", "抹茶拿铁", false, "#DAEABF", "#C8E1CE", "#F7EECF", "#E6ECD2", "#386331", "#F4F8EA"),
        new("apricot", "橙子汽水", false, "#FFD9A8", "#FFE5BD", "#FFD5B4", "#FEEBCA", "#984315", "#FFF5EC"),
        new("frost", "雪原灰白", false, "#E0E8F0", "#F3F4F6", "#E7EDF1", "#D4DFE9", "#375266", "#F5F7FA"),
        new("coral", "珊瑚浅滩", false, "#AEE9EA", "#D7F2E6", "#FEE2CA", "#F7C3BE", "#8B3844", "#FFF7F1"),
    ];

    internal static string SearchTerms => string.Join(' ', Looks.Select(item => item.Name));
    private static Look? Find(string? value) => Looks.FirstOrDefault(s => s.Id == value);
    public static Look? Active => accessibility.HighContrast ? null : Find(Choice);
    private static ElementTheme Mode(string? value) => value switch
    {
        "dark" => ElementTheme.Dark, "light" => ElementTheme.Light,
        _ => Find(value)?.Dark switch { true => ElementTheme.Dark, false => ElementTheme.Light, _ => ElementTheme.Default },
    };

    public static Color Tint(string color, byte alpha = 255)
    {
        var rgb = Ui.Hex(color);
        return Color.FromArgb(alpha, rgb.R, rgb.G, rgb.B);
    }

    public static SolidColorBrush Paint(string color, byte alpha = 255) => new(Tint(color, alpha));

    // 透明度只用于底板和描边，正文使用系统主文本色，避免不同角落对比度变化太大。
    public static SolidColorBrush? BrushFor(string key)
    {
        if (Active is not { } look) return null;
        var dark = look.Dark;
        return key switch
        {
            "SolidBackgroundFillColorBaseBrush" => Paint(look.Base),
            "AcrylicBackgroundFillColorDefaultBrush" => Paint(look.Base, 248),
            "CardBackgroundFillColorDefaultBrush" => dark ? Paint("#0C1322", 100) : Paint("#FFFFFF", 159),
            "CardStrokeColorDefaultBrush" or "DividerStrokeColorDefaultBrush" => dark ? Paint("#FFFFFF", 34) : Paint("#203348", 28),
            "SubtleFillColorSecondaryBrush" => dark ? Paint("#FFFFFF", 22) : Paint("#284256", 14),
            "ControlFillColorSecondaryBrush" => dark ? Paint("#FFFFFF", 31) : Paint("#FFFFFF", 172),
            "TextFillColorSecondaryBrush" => dark ? Paint("#FFFFFF", 204) : Paint("#25313B", 204),
            "TextFillColorTertiaryBrush" => dark ? Paint("#FFFFFF", 163) : Paint("#283D45", 160),
            "AccentFillColorDefaultBrush" or "AccentTextFillColorPrimaryBrush" => Paint(look.Accent),
            "TextOnAccentFillColorPrimaryBrush" => Paint(dark ? "#0D1824" : "#FFFFFF"),
            _ => null,
        };
    }

    private static readonly string[] AccentResources =
    [
        "AccentFillColorDefaultBrush", "AccentFillColorSecondaryBrush", "AccentFillColorTertiaryBrush",
        "AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush", "AccentTextFillColorTertiaryBrush",
        "AccentButtonBackground", "AccentButtonBackgroundPointerOver", "AccentButtonBackgroundPressed",
        "NavigationViewSelectionIndicatorForeground", "TextControlBorderBrushFocused", "ProgressBarIndicatorForeground"
    ];

    private static void SetControls(FrameworkElement root)
    {
        foreach (var key in AccentResources)
        {
            if (Active is not { } look) { if (root.Resources.ContainsKey(key)) root.Resources.Remove(key); continue; }
            var alpha = key.Contains("Pressed") || key.Contains("Tertiary") ? (byte)190 :
                key.Contains("PointerOver") || key.Contains("Secondary") ? (byte)221 : (byte)255;
            root.Resources[key] = Paint(look.Accent, alpha);
        }
    }

    internal static LinearGradientBrush Blend(Color a, Color b, double y = 1) => new()
    {
        StartPoint = new Point(0,0), EndPoint = new Point(1,y),
        GradientStops = { new GradientStop { Color = a, Offset = 0 }, new GradientStop { Color = b, Offset = 1 } },
    };

    // 四个角分别着色。背景与缩略图共用相同的渐变，切换时无需生成位图或访问网络。
    public static Grid Landscape(Look look)
    {
        var background = new Grid { IsHitTestVisible = false, Background = Blend(Tint(look.Top), Tint(look.Far), 0.2) };
        void Layer(double x, string color)
        {
            var center = new Point(x, 1);
            var glow = new RadialGradientBrush
            {
                Center = center, GradientOrigin = center, RadiusX = 0.94, RadiusY = 1.05,
                GradientStops =
                {
                    new GradientStop { Color = Tint(color), Offset = 0 },
                    new GradientStop { Color = Tint(color, 195), Offset = 0.4 },
                    new GradientStop { Color = Tint(color, 0), Offset = 1 },
                },
            };
            background.Children.Add(new Border { Background = glow });
        }
        Layer(0, look.Low); Layer(1, look.Edge);
        return background;
    }

    public static Brush FeatureBackground(Look look) => look.Dark
        ? Blend(Tint(look.Top, 183), Tint(look.Far, 114))
        : Blend(Tint("#FFFFFF", 190), Tint(look.Far, 144));

    private static bool switching;
    private static async Task Select(string id)
    {
        if (switching || id == Choice) return;
        switching = true;
        try
        {
            await App.Settings.Set("native.theme", id);
            App.ApplyTheme();
        }
        catch (Exception ex) { App.Shell?.Notice("没有切换主题，" + ex.Message, true); }
        finally { switching = false; }
    }

    public static Button Picker()
    {
        var button = Ui.Button("换肤", "\uE790");
        var panel = new Flyout();
        var custom = Ui.Button("自定义背景…", "\uE91B", () => { panel.Hide(); App.Shell?.Open("settings", "appearance"); });
        custom.HorizontalAlignment = HorizontalAlignment.Stretch;
        var scroll = new ScrollViewer
        {
            Width = 304, MaxHeight = 380, HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        panel.Opening += (_, _) => { scroll.Content ??= Palette(true, panel.Hide); };
        panel.Content = Ui.Stack(10, scroll, custom);
        button.Flyout = panel;
        Ui.AutomationName(button, "换肤");
        return button;
    }

    // 设置页记住本次使用的筛选；首页弹层单独筛选，不改变设置页的选择。
    private static string category = "all";

    public static FrameworkElement Palette(bool compact = false, Action? hide = null)
    {
        var layout = new Grid { ColumnSpacing = compact ? 6 : 9, RowSpacing = compact ? 6 : 9 };
        var filter = compact ? (EffectiveDark ? "dark" : "light") : category;
        var current = Find(Choice);
        if (current is not null && (filter == "dark" && !current.Dark || filter == "light" && current.Dark)) filter = "all";
        var controls = Ui.Row(5);
        var filters = new Dictionary<string, Button>();
        var classic = new Grid { ColumnSpacing = 6 };
        for (var i = 0; i < 3; i++) classic.ColumnDefinitions.Add(new ColumnDefinition());
        var palette = Ui.Stack(compact ? 8 : 12, controls, layout, classic);
        Ui.AutomationName(palette, "主题");

        void Filter(string id, string name)
        {
            var button = Ui.Button(name);
            button.Padding = new Thickness(compact ? 9 : 14, 5, compact ? 9 : 14, 5);
            Ui.AutomationName(button, "筛选" + name);
            button.Click += (_, _) =>
            {
                filter = id;
                if (!compact) category = filter;
                Refresh();
            };
            filters.Add(id, button);
            controls.Children.Add(button);
        }
        Filter("all", "全部配色");
        Filter("dark", "深色系");
        Filter("light", "浅色系");

        async Task ApplyChoice(string id)
        {
            hide?.Invoke();
            await Select(id);
        }
        void Classic(int index, string id, string title, string glyph)
        {
            var option = Ui.Button(title, compact ? null : glyph, () => _ = ApplyChoice(id), accent: Choice == id);
            option.HorizontalAlignment = HorizontalAlignment.Stretch;
            option.Padding = new Thickness(5);
            Ui.AutomationName(option, "主题 " + title);
            Grid.SetColumn(option, index);
            classic.Children.Add(option);
        }
        Classic(0, "system", "跟随系统", "\uE770");
        Classic(1, "light", "浅色", "\uE706");
        Classic(2, "dark", "深色", "\uE708");

        Button Tile(Look look)
        {
            var on = look.Id == Choice;
            var sample = Landscape(look);
            sample.Height = compact ? 34 : 48;
            sample.CornerRadius = new CornerRadius(7);
            sample.Children.Add(new Border
            {
                Background = Paint(look.Accent), CornerRadius = new CornerRadius(10), Width = 13, Height = 13,
                BorderBrush = Paint("#FFFFFF", 152), BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(7),
            });
            if (on) sample.Children.Add(new Border
            {
                Child = Ui.Icon("\uE73E", 12, Paint("#FFFFFF")), Background = Paint("#132235", 215),
                Padding = new Thickness(4), CornerRadius = new CornerRadius(16),
                Margin = new Thickness(5), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            });
            var caption = Ui.Text(look.Name, compact ? 12 : 13, on ? FontWeights.SemiBold : FontWeights.Normal,
                on ? Ui.Accent : null, false);
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            var item = new Button
            {
                Content = Ui.Stack(4, sample, caption), Padding = new Thickness(on ? 4 : 5),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                BorderThickness = new Thickness(on ? 2 : 1), BorderBrush = on ? Ui.Accent : Ui.CardStroke,
                Background = on ? Ui.Subtle : Ui.CardFill, CornerRadius = new CornerRadius(11),
            };
            Ui.AutomationName(item, "主题 " + look.Name);
            ToolTipService.SetToolTip(item, look.Name + (on ? " · 正在使用" : ""));
            item.Click += async (_, _) => await ApplyChoice(look.Id);
            return item;
        }

        void Arrange(int columns)
        {
            layout.ColumnDefinitions.Clear();
            layout.RowDefinitions.Clear();
            for (var i=0; i<columns; i++) layout.ColumnDefinitions.Add(new ColumnDefinition());
            for (var i=0; i<(layout.Children.Count + columns - 1)/columns; i++)
                layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var i=0; i<layout.Children.Count; i++)
            {
                var tile = (FrameworkElement)layout.Children[i];
                Grid.SetColumn(tile, i % columns);
                Grid.SetRow(tile, i / columns);
            }
        }
        int Columns() => compact ? 3 : layout.ActualWidth switch { > 0 and < 455 => 3, >= 455 and < 650 => 4, _ => 5 };
        void Refresh()
        {
            foreach (var (id, button) in filters)
            {
                button.Background = id == filter ? Ui.Subtle : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                button.BorderBrush = id == filter ? Ui.Accent : Ui.CardStroke;
                button.Foreground = id == filter ? Ui.Accent : Ui.Secondary;
            }
            layout.Children.Clear();
            foreach (var look in Looks.Where(p => filter == "all" || p.Dark == (filter == "dark")))
                layout.Children.Add(Tile(look));
            Arrange(Columns());
        }
        Refresh();
        if (!compact) layout.SizeChanged += (_, _) => { if (layout.ColumnDefinitions.Count != Columns()) Arrange(Columns()); };
        return palette;
    }
}
