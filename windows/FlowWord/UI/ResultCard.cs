using FlowWord.Core;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.Graphics;

namespace FlowWord.UI;

// ResultCard 以译文为主，标题栏可展开原图，原文、重点表达详情和问答由 SentenceView 呈现。
// 每次框选后宽度跟选区宽度走、高度贴合内容（最高到屏幕可用高度）；可拖四边或右下角手柄改大小，改过后本卡不再自动调整。
// 钉住后点击外部不关闭，可同时钉住多张；未钉住时点击外部或按 Esc 关闭
internal sealed class ResultCard
{
    private static readonly List<ResultCard> open = new();
    private static ResultCard? standby;
    // 结果内容与原生窗口分开。关闭时最多留一个空窗口，连续框选或钉住时不再反复创建无标题栏窗口。
    private static Window? spareWindow;
    private readonly Window host;
    // 保留同一个事件源，确保释放时能够移除对应的 Changed 订阅。
    public AppWindow AppWindow { get; }
    private Microsoft.UI.Dispatching.DispatcherQueue DispatcherQueue => host.DispatcherQueue;
    private Action? detachCaption;
    private byte[] pixels = Array.Empty<byte>();
    private int pixelWidth, pixelHeight;
    private CardLayout layout;
    private double scale = 1;
    private bool closed;
    private readonly TextBlock cardTitle = Ui.Strong("框选翻译", 14);
    private int recognition;
    private readonly System.Diagnostics.Stopwatch actualTime = new();
    internal double TextReadyMs { get; private set; }
    internal double? RequestStartedMs { get; private set; }
    private readonly Image thumbnail = new() { Width = 52, Height = 24, Stretch = Stretch.Uniform };
    private readonly Image original = new() { Stretch = Stretch.Uniform, MaxHeight = 220, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Border imagePanel = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(14, 2, 14, 8), CornerRadius = new CornerRadius(6) };
    private readonly IntPtr hwnd;
    private readonly Grid root = new();
    private readonly SentenceView view = new() { Tag = "屏幕框选", HasPopupTools = true };
    private readonly ScrollViewer scroller = new() { HorizontalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly ToggleButton pin = new() { Padding = new Thickness(7), MinWidth = 0 };
    private readonly Border tools = new() { CornerRadius = new CornerRadius(6), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 0, 0), Opacity = 1 };
    private bool shown, pinned, userSized, sizing, fitQueued;
    private bool fitAfterMove;
    private uint? movePointerId;
    private int moveButton;
    private Win32.POINT moveOffset;
    private Win32.POINT movePosition;
    private bool nativeMoving, nativeCaption;
    private RectInt32 captionBounds, captionControls;
    private double captionScale;
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task Ready => ready.Task;
    public string RecognizedText => view.Text;
    internal static SentenceView? TestView => open.LastOrDefault()?.view;
    internal static int TestOpenCount => open.Count;
    public static System.Text.Json.Nodes.JsonArray OpenTexts() => new(open.Select(card => (System.Text.Json.Nodes.JsonNode)System.Text.Json.Nodes.JsonValue.Create(card.view.Text)!).ToArray());

    // 只预热一张不带像素和来源的空窗口。松手后不再同步创建整套窗口和控件。
    public static void Prewarm()
    {
        if (standby is not null) return;
        try { standby = new ResultCard(); }
        catch (Exception ex) { App.Log(ex); }
    }

    public static ResultCard Prepare(SoftwareBitmapSource image, byte[] pixels, int width, int height, CardLayout layout,
        Win32.RECT monitor, double scale, DesktopLearningSource? origin, bool ask = false)
    {
        var card = standby ?? new ResultCard();
        standby = null;
        try
        {
            if (TestHooks.Enabled) TestHooks.TrackCard(card, card.view, pixels);
            card.actualTime.Restart();
            card.pixels = pixels;
            card.pixelWidth = width; card.pixelHeight = height;
            card.layout = layout; card.scale = scale;
            card.view.Source = origin;
            card.view.QuestionFirst = ask;
            if (ask && ShortcutHint.Offer("capture-ask") is { } hint)
                card.view.Extra = () => hint;
            card.cardTitle.Text = ask ? "框选提问" : "框选翻译";
            card.host.Title = "FloWord " + card.cardTitle.Text;
            card.view.SavePicture = () => AnkiExport.EncodePicture(pixels, width, height);
            card.sizing = true;
            Theme.Apply(card.root);
            card.root.Background = Ui.Res("SolidBackgroundFillColorBaseBrush");
            Ui.Place(card.AppWindow, new RectInt32(monitor.Left + (int)Math.Round(layout.Card.X * scale),
                monitor.Top + (int)Math.Round(layout.Card.Y * scale), (int)Math.Round(layout.Card.Width * scale), (int)Math.Round(232 * scale)));
            card.sizing = false;
            // 构造时已有识别占位。定位成功后再接管位图，避免准备中途失败时留下隐藏窗口。
            card.thumbnail.Source = card.original.Source = image;
            return card;
        }
        catch
        {
            card.Close();
            throw;
        }
    }

    // 只读取现有卡片列表，避免让主题事件长期持有已关闭的窗口。
    internal static void RefreshTheme()
    {
        foreach (var card in open.ToArray())
        {
            if (card.closed) continue;
            Theme.Apply(card.root);
            card.root.Background = Ui.Res("SolidBackgroundFillColorBaseBrush");
            if (!card.view.Editing) card.view.Render();
        }
        if (standby is not null)
        {
            Theme.Apply(standby.root);
            standby.root.Background = Ui.Res("SolidBackgroundFillColorBaseBrush");
            standby.view.Render();
        }
    }

    private static Window TakeWindow()
    {
        if (spareWindow is { } idle)
        {
            spareWindow = null;
            return idle;
        }
        var window = new Window { Title = "FloWord 框选翻译" };
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var presenter = (OverlappedPresenter)window.AppWindow.Presenter;
        presenter.SetBorderAndTitleBar(true, false);
        presenter.IsResizable = true; presenter.IsMaximizable = false; presenter.IsMinimizable = false; presenter.IsAlwaysOnTop = true;
        try { window.AppWindow.IsShownInSwitchers = false; } catch { Win32.ToolWindow(handle); }
        Win32.RoundCorners(handle);
        return window;
    }

    private ResultCard()
    {
        host = TakeWindow();
        AppWindow = host.AppWindow;
        hwnd = WinRT.Interop.WindowNative.GetWindowHandle(host);
        view.RecognizeAgain = () => Recognize(true);
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Theme.Apply(root);
        root.Background = Ui.Res("SolidBackgroundFillColorBaseBrush");
        var figure = new Grid { Height = 44, Padding = new Thickness(14, 4, 8, 4) };
        var brand = Ui.Row(8, Ui.Mark(20), cardTitle);
        brand.VerticalAlignment = VerticalAlignment.Center;
        brand.HorizontalAlignment = HorizontalAlignment.Left;
        figure.Children.Add(brand);
        imagePanel.Child = original;
        var snapshot = new ToggleButton
        {
            Content = Ui.Row(5, thumbnail, Ui.Caption("原图")), Padding = new Thickness(6, 3, 6, 3),
            HorizontalContentAlignment = HorizontalAlignment.Center, Width = 102,
        };
        Ui.AutomationName(snapshot, "查看原图");
        ToolTipService.SetToolTip(snapshot, "展开或收起框选原图");
        snapshot.Click += (_, _) =>
        {
            imagePanel.Visibility = snapshot.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            Ui.AutomationName(snapshot, snapshot.IsChecked == true ? "收起原图" : "查看原图");
            QueueFit();
        };
        pin.Content = Ui.Icon("\uE718", 14); ToolTipService.SetToolTip(pin, "钉住：点击外部不关闭，可同时钉住多张"); Ui.AutomationName(pin, "钉住结果卡");
        pin.Click += (_, _) => SetPinned(pin.IsChecked == true);
        var close = Ui.IconButton("\uE711", "关闭结果卡", () => Close(), 14);
        FloatWindow.PreferContent(scroller, close);
        tools.Child = Ui.Row(2, snapshot, pin, close);
        figure.Children.Add(tools);
        var top = Ui.Stack(2, figure, view.Toolbar, imagePanel);
        top.BorderBrush = Ui.CardStroke;
        top.BorderThickness = new Thickness(0, 0, 0, 1);
        root.Children.Add(top);
        root.PointerPressed += (_, args) => BeginMove(args, figure);
        root.PointerMoved += (_, args) => TrackMove(args);
        root.PointerReleased += (_, args) => { if (!args.GetCurrentPoint(root).Properties.IsLeftButtonPressed) EndTrackedMove(args); };
        root.PointerCanceled += (_, args) => EndTrackedMove(args);
        root.PointerCaptureLost += (_, args) => EndTrackedMove(args);
        view.Body.Padding = new Thickness(16, 13, 16, 14);
        view.FocusTop = () => scroller.ChangeView(null, 0, null, true);
        scroller.Content = view.Body; Grid.SetRow(scroller, 1); root.Children.Add(scroller);
        var bottom = new Grid { Padding = new Thickness(12, 8, 4, 6), BorderBrush = Ui.CardStroke, BorderThickness = new Thickness(0, 1, 0, 0) };
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bottom.Children.Add(view.Footer);
        var grip = Grip(); Grid.SetColumn(grip, 1); bottom.Children.Add(grip);
        Grid.SetRow(bottom, 2); root.Children.Add(bottom);
        root.KeyDown += (_, args) => { if (args.Key == Windows.System.VirtualKey.Escape && !view.Editing) { args.Handled = true; if (!view.CloseWord()) Close(); } };
        host.Content = root;
        ConfigureNativeCaption(figure);
        host.Activated += OnActivated;
        host.Closed += OnClosed;
        AppWindow.Changed += OnWindowChanged;
        view.Changed += QueueFit;
        view.Body.SizeChanged += OnContentSizeChanged;
        view.Footer.SizeChanged += OnContentSizeChanged;
        view.Render();
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated && shown && !pinned) Close();
    }

    private void OnWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (args.DidSizeChange && shown && !sizing) userSized = true;
    }

    private void OnContentSizeChanged(object sender, SizeChangedEventArgs args) => QueueFit();

    private void OnClosed(object sender, WindowEventArgs args)
    {
        args.Handled = spareWindow is null;
        Release(systemClose: true);
    }

    public void Close() => Release(systemClose: false);

    private void Release(bool systemClose)
    {
        if (closed) return;
        closed = true; recognition++; shown = false; movePointerId = null;
        open.Remove(this);
        ready.TrySetResult();
        host.Activated -= OnActivated;
        host.Closed -= OnClosed;
        AppWindow.Changed -= OnWindowChanged;
        detachCaption?.Invoke();
        detachCaption = null;
        view.Body.SizeChanged -= OnContentSizeChanged;
        view.Footer.SizeChanged -= OnContentSizeChanged;
        view.Changed -= QueueFit;
        view.DetachPopup();
        view.SavePicture = null;
        view.RecognizeAgain = null;
        view.FocusTop = null;
        pixels = Array.Empty<byte>();
        var resource = thumbnail.Source as SoftwareBitmapSource;
        thumbnail.Source = original.Source = null;
        resource?.Dispose();
        var queue = DispatcherQueue;
        AppWindow.Hide();
        host.Content = null;
        if (spareWindow is null) spareWindow = host;
        else if (!systemClose) host.Close();
        queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Prewarm);
    }

    // ConfigureNativeCaption 把顶部区域登记为系统标题栏，按钮继续接收原有的客户区输入
    private void ConfigureNativeCaption(FrameworkElement figure)
    {
        var input = InputNonClientPointerSource.GetForWindowId(AppWindow.Id);
        if (input is null) return;
        XamlRoot? attached = null;
        void ScaleChanged(XamlRoot xamlRoot, XamlRootChangedEventArgs args)
        {
            if (xamlRoot.RasterizationScale != captionScale) UpdateNativeCaption(input, figure);
        }
        void Loaded(object sender, RoutedEventArgs args)
        {
            if (closed) return;
            if (attached is not null) attached.Changed -= ScaleChanged;
            attached = root.XamlRoot;
            if (attached is not null) attached.Changed += ScaleChanged;
            UpdateNativeCaption(input, figure);
        }
        void Resized(object sender, SizeChangedEventArgs args) => UpdateNativeCaption(input, figure);
        void StartMove(InputNonClientPointerSource sender, object args) => nativeMoving = true;
        void EndMove(InputNonClientPointerSource sender, object args)
        {
            nativeMoving = false;
            CompleteDeferredFit();
        }
        root.Loaded += Loaded;
        root.SizeChanged += Resized;
        figure.SizeChanged += Resized;
        tools.SizeChanged += Resized;
        input.EnteredMoveSize += StartMove;
        input.ExitedMoveSize += EndMove;
        detachCaption = () =>
        {
            if (attached is not null) attached.Changed -= ScaleChanged;
            root.Loaded -= Loaded;
            root.SizeChanged -= Resized;
            figure.SizeChanged -= Resized;
            tools.SizeChanged -= Resized;
            input.EnteredMoveSize -= StartMove;
            input.ExitedMoveSize -= EndMove;
        };
    }

    // UpdateNativeCaption 按当前 DPI 更新拖动区域，保留顶部按钮的位置和尺寸
    private void UpdateNativeCaption(InputNonClientPointerSource input, FrameworkElement figure)
    {
        if (closed || root.XamlRoot is not { } xamlRoot || root.ActualWidth <= 0 || figure.ActualHeight <= 0) return;
        var dpi = xamlRoot.RasterizationScale;
        captionScale = dpi;
        var figureRect = figure.TransformToVisual(root).TransformBounds(new Rect(0, 0, figure.ActualWidth, figure.ActualHeight));
        var toolsRect = tools.TransformToVisual(root).TransformBounds(new Rect(0, 0, tools.ActualWidth, tools.ActualHeight));
        var caption = ToPixels(new Rect(0, 0, root.ActualWidth, figureRect.Bottom), dpi);
        var controls = ToPixels(toolsRect, dpi);
        if (nativeCaption && caption.Equals(captionBounds) && controls.Equals(captionControls)) return;
        // 划开按钮矩形，从系统拖动区中排除按钮；原有点击与悬停事件继续由 WinUI 处理
        var top = Math.Clamp(controls.Y, 0, caption.Height);
        var bottom = Math.Clamp(controls.Y + controls.Height, top, caption.Height);
        var left = Math.Clamp(controls.X, 0, caption.Width);
        var right = Math.Clamp(controls.X + controls.Width, left, caption.Width);
        RectInt32[] regions =
        [
            new(0, 0, caption.Width, top),
            new(0, top, left, bottom - top),
            new(right, top, caption.Width - right, bottom - top),
            new(0, bottom, caption.Width, caption.Height - bottom)
        ];
        input.SetRegionRects(NonClientRegionKind.Caption, regions.Where(rect => rect.Width > 0 && rect.Height > 0).ToArray());
        captionBounds = caption;
        captionControls = controls;
        nativeCaption = true;
    }

    private static RectInt32 ToPixels(Rect rect, double dpi)
    {
        var left = (int)Math.Round(rect.Left * dpi);
        var top = (int)Math.Round(rect.Top * dpi);
        return new RectInt32(left, top, (int)Math.Round(rect.Right * dpi) - left, (int)Math.Round(rect.Bottom * dpi) - top);
    }

    // BeginMove 主键按下时捕获鼠标，并记录抓取点相对窗口的偏移
    private void BeginMove(PointerRoutedEventArgs args, FrameworkElement figure)
    {
        if (!shown || nativeCaption || movePointerId.HasValue || args.Pointer.PointerDeviceType != PointerDeviceType.Mouse) return;
        var point = args.GetCurrentPoint(figure);
        if (point.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed || point.Position.Y >= figure.ActualHeight) return;
        var toolsPoint = args.GetCurrentPoint(tools).Position;
        if (toolsPoint.X >= 0 && toolsPoint.X < tools.ActualWidth && toolsPoint.Y >= 0 && toolsPoint.Y < tools.ActualHeight) return;
        var button = Win32.PrimaryMouseButton();
        if (!Win32.KeyDown(button) || !Win32.GetCursorPos(out var pressedAt) ||
            !Win32.GetWindowRect(hwnd, out var rect) || !root.CapturePointer(args.Pointer)) return;
        movePointerId = args.Pointer.PointerId;
        moveButton = button;
        moveOffset = new Win32.POINT { X = rect.Left - pressedAt.X, Y = rect.Top - pressedAt.Y };
        movePosition = new Win32.POINT { X = rect.Left, Y = rect.Top };
        args.Handled = true;
    }

    // TrackMove 只在主键仍按住时移动，跳过重复坐标和位置预变更通知
    private void TrackMove(PointerRoutedEventArgs args)
    {
        if (movePointerId != args.Pointer.PointerId) return;
        if (!args.GetCurrentPoint(root).Properties.IsLeftButtonPressed || !Win32.KeyDown(moveButton))
        {
            EndTrackedMove(args);
            return;
        }
        args.Handled = true;
        if (!Win32.GetCursorPos(out var cursor)) return;
        var x = cursor.X + moveOffset.X;
        var y = cursor.Y + moveOffset.Y;
        if (x == movePosition.X && y == movePosition.Y) return;
        if (Win32.SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0,
            Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | Win32.SWP_NOSENDCHANGING))
            movePosition = new Win32.POINT { X = x, Y = y };
    }

    // EndTrackedMove 松手或丢失捕获时结束拖动，再处理积压的自动调整尺寸请求
    private void EndTrackedMove(PointerRoutedEventArgs args)
    {
        if (movePointerId != args.Pointer.PointerId) return;
        movePointerId = null;
        root.ReleasePointerCapture(args.Pointer);
        CompleteDeferredFit();
    }

    private void CompleteDeferredFit()
    {
        if (!fitAfterMove) return;
        fitAfterMove = false;
        QueueFit();
    }

    private void SetPinned(bool value)
    {
        pinned = value; pin.IsChecked = pinned;
        if (value) DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Prewarm);
        pin.Content = Ui.Icon(pinned ? "\uE840" : "\uE718", 14);
        Ui.AutomationName(pin, pinned ? "取消钉住结果卡" : "钉住结果卡");
        tools.Opacity = 1;
    }

    public static bool TestPinAndClose()
    {
        if (open.LastOrDefault() is not { } card) return false;
        card.SetPinned(true);
        var pinned = card.pinned && card.pin.IsChecked == true;
        card.Close();
        return pinned && !open.Contains(card);
    }

    // Grip 右下角拖动手柄
    private FrameworkElement Grip()
    {
        var canvas = new Canvas { Width = 14, Height = 14, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 0, 0, 0), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        foreach (var (x, y) in new[] { (10, 2), (6, 6), (10, 6), (2, 10), (6, 10), (10, 10) }) { var dot = new Ellipse { Width = 2.2, Height = 2.2, Fill = Ui.Tertiary }; Canvas.SetLeft(dot, x); Canvas.SetTop(dot, y); canvas.Children.Add(dot); }
        ToolTipService.SetToolTip(canvas, "拖动调整大小");
        canvas.PointerPressed += (_, args) => { if (args.GetCurrentPoint(canvas).Properties.IsLeftButtonPressed) { userSized = true; Win32.BeginResize(hwnd); } };
        return canvas;
    }

    // 首个可信结果即开始翻译。只有低置信度英语才等待随包复核，避免同一截图发起两轮模型请求。
    public async Task<bool> Recognize(bool retry = false, string? fallback = null)
    {
        var current = ++recognition;
        var locale = LearningLanguages.Forced;
        var requestProfile = LearningLanguages.Current().ToJsonString();
        var priorText = fallback ?? (retry ? view.Text : "");
        if (retry) view.Recognizing();
        try
        {
            var input = OcrService.PrepareCapture(pixels, pixelWidth, pixelHeight);
            OcrLayoutResult? chosen;
            if (locale is not null and not "en" || locale is null && !LearningLanguageDetector.EnglishOnly(LearningLanguages.Enabled))
            {
                chosen = await OcrService.RecognizeConfigured(input, pixelWidth, pixelHeight);
            }
            else
            {
                var hasEnglish = OcrService.HasEnglish;
                var windows = OcrService.RecognizeStructured(input, pixelWidth, pixelHeight);
                var review = hasEnglish ? null : OcrService.StartEnglishReview(input, pixelWidth, pixelHeight);
                var result = await windows;
                if (closed || current != recognition) return false;
                var text = result?.Text.Trim() ?? "";
                var usable = System.Text.RegularExpressions.Regex.IsMatch(text, "[A-Za-z]{2}");
                chosen = usable ? result : null;
                // 中文系统引擎有时把英语词拆开或错误混用大小写。可疑结果先复核，避免发错文字或重复请求。
                var suspicious = !usable || System.Text.RegularExpressions.Regex.IsMatch(text,
                    @"[\u3000-\u303F\u4E00-\u9FFF\uFF00-\uFFEF]|[a-z][A-Z]|\b[A-Z]{2}\s+[a-z]{1,2}\b|[|¦]");
                // 可疑的行首残片或乱码也需要复核。正常路径和代码保留原样。
                var noisy = usable && result!.Units.All(unit => unit.Translatable) &&
                    System.Text.RegularExpressions.Regex.IsMatch(text, @"^[\\|¦]\s+[A-Za-z]{2}|[\uFFFD\u0000]|(?:^|\s)[|¦](?:\s|$)");
                if (!hasEnglish || !usable || noisy)
                {
                    review ??= OcrService.StartEnglishReview(input, pixelWidth, pixelHeight);
                    if (await Task.WhenAny(review, Task.Delay(suspicious || noisy ? 4500 : 430)) == review &&
                        review.IsCompletedSuccessfully &&
                        await review is { Text.Length: > 0 } candidate)
                    {
                        if (!usable || await Task.Run(() =>
                        {
                            var dictionary = new DictionaryService();
                            return OcrService.Score(candidate.Text, dictionary) > OcrService.Score(text, dictionary) + (suspicious && !hasEnglish ? -0.01 : 0.04);
                        })) chosen = candidate;
                    }
                }
            }

            if (closed || current != recognition || view.Editing) return false;
            if (requestProfile != LearningLanguages.Current().ToJsonString())
            {
                // 识别进行中另一张卡修改了语言，丢弃旧语言的结果。
                return await Recognize(true, priorText);
            }
            var final = chosen?.Text.Trim() ?? "";
            HostCommands.LastRecognition = final;
            if (chosen is null || final.Length == 0)
            {
                if (priorText.Length > 0) view.KeepOriginal(priorText, "没有识别到新的文字，已保留原文。");
                else view.SetEmpty("没有认出清晰文字。可切换上方原文语言后重新识别，或手动输入。");
                return priorText.Length > 0;
            }
            TextReadyMs = actualTime.Elapsed.TotalMilliseconds;
            view.SetLayout(chosen, false, language: locale);
            if (view.QuestionFirst)
            {
                view.OpenQuestion();
                return true;
            }
            if (view.Source is { } source) _ = source.Record(final);
            if ((chosen.Units.Count == 0 || chosen.Units.Any(unit => unit.Translatable)) &&
                App.Settings.Flag("flowword.onlineTranslation.v1") &&
                App.Settings.Get("flowword.image.settings.v1")?["autoTranslate"]?.GetValue<bool>() != false)
            {
                RequestStartedMs = actualTime.Elapsed.TotalMilliseconds;
                _ = view.Translate();
            }
            return true;
        }
        catch (Exception failure)
        {
            if (closed || current != recognition || view.Editing) return false;
            if (priorText.Length > 0) view.KeepOriginal(priorText, "重新识别失败，已保留原文。");
            else view.SetEmpty("识别失败，原图仍在。 " + failure.Message);
            return priorText.Length > 0;
        }
        finally { if (current == recognition || closed) ready.TrySetResult(); }
    }

    // 飞入结束时直接显示已准备好的正文。识别与翻译独立运行，均无需等待动效。
    public void Reveal(bool pinnedAtOpen = false, CaptureFrameProbe? probe = null)
    {
        if (pinnedAtOpen) SetPinned(true);
        open.Add(this);
        foreach (var other in open.ToArray()) if (other != this && !other.pinned) other.Close();
        Fit();
        probe?.Mark("measured");
        if (MainWindow.NoActivateTest) AppWindow.Show(false);
        else { AppWindow.Show(true); host.Activate(); }
        shown = true;
        if (view.QuestionFirst && !MainWindow.NoActivateTest) view.FocusQuestionInput();
        probe?.Mark("shown");
    }

    private void QueueFit()
    {
        if (closed || !shown || fitQueued) return;
        fitQueued = true;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => { fitQueued = false; Fit(); });
    }

    // Fit 让窗口高度贴合内容，最高到屏幕可用高度；多组长文自动给足阅读宽度；向下放不下时整体上移。用户改过大小后不再自动调整
    private void Fit()
    {
        if (closed || userSized) return;
        if (nativeMoving || movePointerId.HasValue)
        {
            fitAfterMove = true;
            return;
        }
        var current = shown ? root.XamlRoot?.RasterizationScale ?? scale : scale;
        var size = AppWindow.Size;
        var position = AppWindow.Position;
        var (_, work, _) = Win32.MonitorAt(new Win32.POINT { X = position.X + size.Width / 2, Y = position.Y + 10 });
        var gap = (int)(CardLayout.Edge * current);
        var frameX = Math.Max(0, size.Width - AppWindow.ClientSize.Width);
        var targetDipWidth = Math.Max(AppWindow.ClientSize.Width / current, view.IsMultiGroup ? Math.Min(540, Math.Max(layout.Card.Width, 440)) : layout.Card.Width);
        var maxWinWidth = Math.Max(320, work.Width - gap * 2);
        var winWidth = Math.Min(maxWinWidth, (int)Math.Round(targetDipWidth * current) + frameX);
        var width = Math.Max(240, (winWidth - frameX) / current);
        root.Measure(new Size(width, double.PositiveInfinity));
        var desired = Math.Min(layout.MaxHeight, Math.Max(180, root.DesiredSize.Height));
        var height = (int)Math.Round(desired * current) + Math.Max(0, size.Height - AppWindow.ClientSize.Height);   // 加上窗口外框，内容不被截断
        var x = Math.Clamp(position.X, work.Left + gap, Math.Max(work.Left + gap, work.Right - gap - winWidth));
        var y = position.Y; if (y + height > work.Bottom - gap) y = Math.Max(work.Top + gap, work.Bottom - gap - height);
        if (Math.Abs(size.Width - winWidth) <= 2 && Math.Abs(size.Height - height) <= 2 && x == position.X && y == position.Y) return;
        sizing = true; AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(x, y, winWidth, height)); sizing = false;
    }
}
