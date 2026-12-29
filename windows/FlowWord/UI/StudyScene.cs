using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using ShapePath = Microsoft.UI.Xaml.Shapes.Path;

namespace FlowWord.UI;

// 纯矢量风景，随主题换色。它只作装饰，不遮挡输入、朗读或取词操作。
internal static class StudyScene
{
    private sealed record Colors(string Sky, string Horizon, string Sun, string Haze, string Ridge, string Trees, string Lake);

    public static Viewbox Postcard()
    {
        var canvas = new Canvas { Width = 340, Height = 168, IsHitTestVisible = false };
        var colors = Theme.Choice switch
        {
            "dusk" => new Colors("#482947", "#F09A70", "#FFE69A", "#AC5964", "#6C344F", "#341F3D", "#BC7069"),
            "iris" => new Colors("#242354", "#B693ED", "#FFDAAD", "#695CA6", "#453C85", "#1F234C", "#7775CD"),
            "mint" => new Colors("#86DAD6", "#FFE9B9", "#FFFBD0", "#6DB8AC", "#338C91", "#155969", "#64BFB1"),
            "peach" => new Colors("#F1AFA3", "#FFE9C9", "#FFF1B6", "#D98085", "#955274", "#4C315C", "#D5A0AB"),
            "cobalt" => new Colors("#10356D", "#61C2DD", "#FFEBB2", "#406FB1", "#284B85", "#0B254C", "#2F88BD"),
            "pine" => new Colors("#174038", "#81BBA1", "#FDE5BA", "#4C8973", "#2E6559", "#0C352E", "#489983"),
            "obsidian" => new Colors("#20242D", "#D3A562", "#FFE194", "#906F42", "#5B4A34", "#211E22", "#A38755"),
            "berry" => new Colors("#472441", "#DB8193", "#FFE6A9", "#A54B72", "#6C2C53", "#321832", "#BA5973"),
            "neon" => new Colors("#332289", "#EC65AC", "#85F7ED", "#9248AF", "#673FB0", "#191D54", "#477DDD"),
            "slate" => new Colors("#384951", "#94AABF", "#F4F4E7", "#65798B", "#435A71", "#222A36", "#7994A1"),
            "firefly" => new Colors("#173F3C", "#BDDC75", "#FCF5A6", "#6C974B", "#466F40", "#14382B", "#7BA963"),
            "cream" => new Colors("#E7BF84", "#FFF1D3", "#FFF8CF", "#BD986C", "#987458", "#644739", "#D9B488"),
            "bluebell" => new Colors("#71B4EC", "#EBF9FF", "#FFF6C2", "#76A7D4", "#447FBA", "#234D84", "#82BFEB"),
            "lilac" => new Colors("#A695DF", "#F6D3E8", "#FFF5D1", "#B098D1", "#7961B0", "#45376F", "#B2A3EB"),
            "sakura" => new Colors("#EC9FAC", "#FEE4D7", "#FFF6CC", "#D989A6", "#B95E82", "#743A59", "#F9ABC2"),
            "matcha" => new Colors("#8DB787", "#FBE8AF", "#FFFAC5", "#80A969", "#577D52", "#34593F", "#A5BD73"),
            "apricot" => new Colors("#EF9862", "#FFD88C", "#FFF9C4", "#D88250", "#AF5639", "#763836", "#F69861"),
            "frost" => new Colors("#91ACBF", "#F2F5F8", "#FFF6CC", "#96AEBC", "#638092", "#3D4B5A", "#B4D0DD"),
            "coral" => new Colors("#69CDCF", "#FBD9B1", "#FFF6CA", "#E6937E", "#4F8790", "#20495B", "#67C4BD"),
            _ => new Colors("#123E55", "#77CCB0", "#FCEDBC", "#468F91", "#256671", "#0D3949", "#4CA29B"),
        };
        void Place(UIElement shape, double x = 0, double y = 0)
        {
            Canvas.SetLeft(shape, x); Canvas.SetTop(shape, y); canvas.Children.Add(shape);
        }
        void Dot(double x, double y, double radius, string color, byte opacity = 255) =>
            Place(new Ellipse { Width = 2 * radius, Height = 2 * radius, Fill = Theme.Paint(color, opacity) }, x - radius, y - radius);
        void Land(string fill, params (double X, double Y)[] points)
        {
            var shape = new Polygon { Fill = Theme.Paint(fill) };
            foreach (var (x, y) in points) shape.Points.Add(new Point(x, y));
            Place(shape);
        }
        void Glint(double x, double y, double width, double height, string color, byte alpha) =>
            Place(new Rectangle { Width = width, Height = height, RadiusX = height / 2, RadiusY = height / 2, Fill = Theme.Paint(color, alpha) }, x, y);
        Place(new Rectangle
        {
            Width = 340, Height = 168, Fill = new LinearGradientBrush
            {
                StartPoint = new Point(0,0), EndPoint = new Point(0.15,1),
                GradientStops = { new GradientStop { Offset=0, Color=Ui.Hex(colors.Sky) },
                    new GradientStop { Offset=0.68, Color=Ui.Hex(colors.Horizon) }, new GradientStop { Offset=1, Color=Ui.Hex(colors.Lake) } },
            },
        });
        Dot(112, 64, 49, colors.Sun, 24); Dot(112, 64, 39, colors.Sun, 36); Dot(112, 64, 27, colors.Sun);
        foreach (var (x,y) in new[] { (31,24),(51,40),(74,12),(159,28),(213,17),(294,62),(307,24),(266,13) })
        {
            Dot(x, y, 1.3, "#FFFFFF", 172);
            if (x % 2 == 0) { Glint(x - 4, y - .6, 8, 1.2, "#FFFFFF", 165); Glint(x - .6, y - 4, 1.2, 8, "#FFFFFF", 165); }
        }
        Glint(65, 75, 58, 2.2, colors.Sun, 104);
        Glint(124, 77, 34, 1.7, colors.Sun, 116);
        Land(colors.Haze,(0,95),(55,59),(85,82),(119,95),(160,68),(188,87),(229,57),(275,85),(312,62),(340,70),(340,112),(0,112));
        Land(colors.Ridge,(0,66),(51,82),(101,103),(161,92),(187,96),(227,81),(249,89),(296,65),(340,52),(340,114),(0,114));
        Land(colors.Lake,(0,111),(340,111),(340,168),(0,168));
        Land(colors.Trees,(0,88),(56,108),(87,119),(30,121),(4,151),(99,168),(0,168));
        Land(colors.Trees,(183,115),(250,98),(302,87),(340,76),(340,168),(218,168),(303,147),(248,133),(282,118));
        void Tree(double x, double y, double radius)
        {
            for (var j=0; j<3; j++)
            {
                var w=radius*(1-.15*j);
                Land(colors.Trees,(x-w,y-radius*j),(x+w,y-radius*j),(x,y-radius*(j+2.1)));
            }
        }
        Tree(10,102,14); Tree(28,108,10); Tree(44,110,6); Tree(233,106,6);
        Tree(255,105,10); Tree(270,99,7); Tree(287,100,10); Tree(309,101,16); Tree(331,98,12);
        foreach (var (x,y,len) in new[] { (96,115,34),(89,120,17),(109,120,30),(78,127,36),(119,128,18),(96,136,43),(83,145,15),(102,145,27),(76,155,63) })
            Glint(x,y,len,1.7,colors.Sun,157);
        Glint(173,126,25,1.5,"#FFFFFF",110); Glint(196,139,53,1.5,"#FFFFFF",110); Glint(164,152,19,1.5,"#FFFFFF",110);
        // 纸飞机和虚线航迹
        var arc = new PathFigure { StartPoint = new Point(135, 106) };
        arc.Segments.Add(new BezierSegment { Point1 = new Point(210,84), Point2 = new Point(144,55), Point3 = new Point(157,81) });
        arc.Segments.Add(new BezierSegment { Point1 = new Point(171,105), Point2 = new Point(211,68), Point3 = new Point(226,49) });
        Place(new ShapePath
        {
            Stroke = Theme.Paint("#FFFFFF", 195), StrokeThickness = 1.7, StrokeDashArray = new DoubleCollection { 2.3, 3.4 },
            Data = new PathGeometry { Figures = { arc } },
        });
        Land("#EAF8FF",(203,36),(275,17),(232,44));
        Land("#9AC9E3",(232,44),(275,17),(228,62));
        Land("#FFFDF5",(238,46),(275,17),(251,61));
        Land("#C9E6F8",(228,62),(238,46),(243,51));
        return new Viewbox { Child = canvas, Stretch = Stretch.Uniform, IsHitTestVisible = false };
    }

    public static FrameworkElement WithArt(FrameworkElement body, double width = 232)
    {
        if (new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast) return body;
        var picture = new Border
        {
            Width = width, CornerRadius = new CornerRadius(14), Child = Postcard(),
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
        };
        var layout = Ui.WithAction(body, picture, 24);
        layout.SizeChanged += (_, args) =>
        {
            var show = args.NewSize.Width >= 650;
            picture.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            layout.ColumnSpacing = show ? 24 : 0;
        };
        return layout;
    }
}
