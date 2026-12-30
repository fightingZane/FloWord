using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace FlowWord.UI;

// 单词和释义共用一块短暂的停留区。浮层不占用原文高度，也不捕获下一次点词。
internal sealed class WordTip : IDisposable
{
    private const double Margin = 8, Gap = 4;
    private readonly Grid root;
    private readonly Canvas layer = new();
    private readonly Border shade = new() { IsHitTestVisible = false };
    private readonly ScrollViewer? ownerScroll;
    private readonly Border surface;
    private readonly ScrollViewer scroll;
    private readonly DispatcherQueueTimer leave;
    private readonly PointerEventHandler moved, down;
    private readonly Action dismiss;
    private TextBlock line;
    private Hyperlink link;
    private Point? pressed;
    private bool disposed, trackingMouse;
    private readonly double scrollOffset;
    internal Rect Anchor { get; private set; }
    internal Rect Bounds => new(Canvas.GetLeft(surface), Canvas.GetTop(surface), surface.ActualWidth, surface.ActualHeight);

    public WordTip(TextBlock source, Hyperlink target, Point? press, Action close)
    {
        line = source;
        link = target;
        pressed = press;
        trackingMouse = press.HasValue;
        dismiss = close;
        root = (Grid)line.XamlRoot.Content;
        for (var node = VisualTreeHelper.GetParent(line); node != null; node = VisualTreeHelper.GetParent(node))
            if (node is ScrollViewer parent) { ownerScroll = parent; break; }
        if (ownerScroll is not null)
        {
            scrollOffset = ownerScroll.VerticalOffset;
            ownerScroll.ViewChanged += OwnerScrolled;
        }
        scroll = new ScrollViewer
        {
            HorizontalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(13, 9, 13, 10),
        };
        surface = new Border
        {
            Child = scroll, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            BorderBrush = Ui.Res("DividerStrokeColorDefaultBrush"), Background = Ui.Res("SolidBackgroundFillColorBaseBrush"),
            RequestedTheme = Theme.Requested, Shadow = new ThemeShadow(), Translation = new System.Numerics.Vector3(0, 0, 42),
        };
        if (!new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast)
        {
            shade.Background = Theme.Paint("#030D16", Theme.EffectiveDark ? (byte)72 : (byte)32);
            Grid.SetRowSpan(shade, Math.Max(1, root.RowDefinitions.Count));
            Grid.SetColumnSpan(shade, Math.Max(1, root.ColumnDefinitions.Count));
            Canvas.SetZIndex(shade, 99);
            root.Children.Add(shade);
        }
        Grid.SetRowSpan(layer, Math.Max(1, root.RowDefinitions.Count));
        Grid.SetColumnSpan(layer, Math.Max(1, root.ColumnDefinitions.Count));
        Canvas.SetZIndex(layer, 100);
        layer.Children.Add(surface);
        root.Children.Add(layer);
        leave = line.DispatcherQueue.CreateTimer();
        leave.Interval = TimeSpan.FromMilliseconds(140);
        leave.IsRepeating = false;
        leave.Tick += OnLeave;
        moved = OnMoved;
        down = OnPressed;
        root.AddHandler(UIElement.PointerMovedEvent, moved, true);
        root.AddHandler(UIElement.PointerPressedEvent, down, true);
        root.PointerExited += OnExit;
        surface.PointerEntered += OnEnter;
        surface.PointerExited += OnExit;
        root.PreviewKeyDown += OnKey;
        surface.SizeChanged += OnResize;
        root.SizeChanged += OnResize;
        Rebind(source, target);
    }

    // 译文或收藏状态返回时原文可能重新排版。跟随同一处词，不沿用已卸载的文本坐标。
    internal void Rebind(TextBlock source, Hyperlink target)
    {
        line.Unloaded -= OnUnloaded;
        line.Loaded -= OnLoaded;
        if (line != source) pressed = null;
        line = source;
        link = target;
        link.UnderlineStyle = UnderlineStyle.Single;
        line.Unloaded += OnUnloaded;
        line.Loaded += OnLoaded;
    }

    internal void Show(UIElement body)
    {
        if (disposed) return;
        scroll.Content = body;
        if (line.IsLoaded) Place();
    }

    private void Place()
    {
        if (disposed || !line.IsLoaded || line.XamlRoot != root.XamlRoot) return;
        var size = new Size(root.ActualWidth, root.ActualHeight);
        var start = link.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        var end = link.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
        var x = Math.Min(start.X, end.X);
        var y = start.Y;
        var width = Math.Abs(start.X - end.X);
        var height = Math.Max(1, start.Height);
        // 特别长的词可能跨行，停留区只取实际点击的那一行。
        if (Math.Abs(end.Y - start.Y) > height / 2)
        {
            var row = pressed is { } point ? Math.Round((point.Y - start.Y - height / 2) / line.LineHeight) : 0;
            y = Math.Clamp(start.Y + row * line.LineHeight, start.Y, end.Y);
            x = y <= start.Y + 1 ? start.X : 0;
            width = (y >= end.Y - 1 ? end.X : line.ActualWidth) - x;
        }
        Anchor = line.TransformToVisual(root).TransformBounds(new Rect(x, y, Math.Max(1, width), height));
        var below = size.Height - Anchor.Bottom - Margin - Gap;
        var above = Anchor.Top - 48 - Gap;
        var available = Math.Max(below, above);
        if (available < 1 || size.Width <= Margin * 2) return;
        surface.Width = Math.Min(316, size.Width - Margin * 2);
        surface.MaxHeight = Math.Min(360, available);
        surface.Measure(new Size(surface.Width, surface.MaxHeight));
        var h = Math.Min(surface.MaxHeight, surface.DesiredSize.Height);
        Canvas.SetLeft(surface, Math.Clamp(Anchor.Left + Anchor.Width / 2 - surface.Width / 2,
            Margin, Math.Max(Margin, size.Width - Margin - surface.Width)));
        Canvas.SetTop(surface, below >= above ? Anchor.Bottom + Gap : Anchor.Top - Gap - h);
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => Place();
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        // Render 可能在同一帧重新绑定一个同位置的 Hyperlink。
        line.DispatcherQueue.TryEnqueue(() => { if (!disposed && !line.IsLoaded) dismiss(); });
    }
    private void OnResize(object sender, SizeChangedEventArgs e) => Place();
    private void OwnerScrolled(object? sender, ScrollViewerViewChangedEventArgs args)
    {
        if (ownerScroll is null) return;
        if (Math.Abs(ownerScroll.VerticalOffset - scrollOffset) > 1) dismiss();
        else Place();
    }
    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Escape) return;
        e.Handled = true;
        dismiss();
    }
    private void OnLeave(DispatcherQueueTimer sender, object args) => dismiss();
    private void OnEnter(object sender, PointerRoutedEventArgs args)
    {
        if (args.Pointer.PointerDeviceType == PointerDeviceType.Mouse) trackingMouse = true;
        leave.Stop();
    }
    private void OnExit(object sender, PointerRoutedEventArgs args)
    {
        if (!trackingMouse || args.Pointer.PointerDeviceType != PointerDeviceType.Mouse) return;
        if (ReferenceEquals(sender, root)) CheckPointer(new Point(-1, -1));
        else CheckPointer(args.GetCurrentPoint(root).Position);
    }
    private void OnMoved(object sender, PointerRoutedEventArgs args)
    {
        if (args.Pointer.PointerDeviceType != PointerDeviceType.Mouse) return;
        var point = args.GetCurrentPoint(root).Position;
        // 键盘触发时不让留在窗口别处的鼠标误关释义。
        if (!trackingMouse && (Anchor.Contains(point) || Bounds.Contains(point))) trackingMouse = true;
        if (trackingMouse) CheckPointer(point);
    }
    private void OnPressed(object sender, PointerRoutedEventArgs args)
    {
        var point = args.GetCurrentPoint(root).Position;
        if (!Anchor.Contains(point) && !Bounds.Contains(point)) dismiss();
    }
    internal void CheckPointer(Point point)
    {
        if (disposed) return;
        if (Anchor.Contains(point) || Bounds.Contains(point)) leave.Stop();
        else if (!leave.IsRunning) leave.Start();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        leave.Stop();
        leave.Tick -= OnLeave;
        root.RemoveHandler(UIElement.PointerMovedEvent, moved);
        root.RemoveHandler(UIElement.PointerPressedEvent, down);
        root.PointerExited -= OnExit;
        root.SizeChanged -= OnResize;
        if (ownerScroll is not null) ownerScroll.ViewChanged -= OwnerScrolled;
        line.Loaded -= OnLoaded;
        line.Unloaded -= OnUnloaded;
        surface.PointerEntered -= OnEnter;
        surface.PointerExited -= OnExit;
        surface.SizeChanged -= OnResize;
        root.PreviewKeyDown -= OnKey;
        link.UnderlineStyle = UnderlineStyle.None;
        root.Children.Remove(layer);
        if (shade.Parent == root) root.Children.Remove(shade);
        scroll.Content = null;
    }
}
